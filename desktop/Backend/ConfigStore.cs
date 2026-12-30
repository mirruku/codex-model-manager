using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Tomlyn;
using Tomlyn.Model;

namespace CodexModelManager.Backend
{
    internal static class StoreConstants
    {
        public static readonly string[] EffortSequence =
        {
            "minimal", "low", "medium", "high", "xhigh", "max", "ultra", "persistent",
        };

        public static readonly string[] DefaultEffortChoices = { "low", "medium", "high", "xhigh", "max" };

        public static readonly HashSet<string> ReservedProviderIds =
            new HashSet<string>(new[] { "openai", "ollama", "lmstudio" }, StringComparer.Ordinal);

        public static readonly Dictionary<string, string> BuiltinProviderNames = new Dictionary<string, string>
        {
            { "openai", "OpenAI" },
            { "ollama", "Ollama" },
            { "lmstudio", "LM Studio" },
        };

        public static readonly Dictionary<string, string> EffortDescriptions = new Dictionary<string, string>
        {
            { "minimal", "Minimal reasoning with the fastest responses" },
            { "low", "Fast responses with lighter reasoning" },
            { "medium", "Balances speed and reasoning depth" },
            { "high", "Greater reasoning depth for complex problems" },
            { "xhigh", "Extra high reasoning depth for complex problems" },
            { "max", "Maximum reasoning depth for the hardest problems" },
            { "ultra", "Maximum reasoning with automatic task delegation" },
            { "persistent", "Keep working on long-running tasks" },
        };

        public const string FallbackBaseInstructions =
            "You are Codex, an AI coding agent working in a shared workspace with the user.\n\n" +
            "Help the user complete their task in the workspace. Inspect existing files before changing them, " +
            "follow the project conventions, and use the available tools to make and verify changes. " +
            "Keep the user informed as you work and report what changed.\n\n" +
            "Do not claim to have completed work you have not done. Prefer concise, clear communication over long explanations.";
    }

    internal sealed class ModelFacts
    {
        public bool Reasoning { get; set; }
        public List<string> Efforts { get; set; } = new List<string>();
        public string DefaultEffort { get; set; } = "";
        public long ContextWindow { get; set; }
        public bool ImageInput { get; set; }
    }

    internal sealed class ConfigSnapshot
    {
        public string Path { get; set; }
        public bool Exists { get; set; }
        public string Text { get; set; }
        public TomlTable Table { get; set; }
    }

    internal sealed class CatalogSnapshot
    {
        public string Path { get; set; }
        public bool Configured { get; set; }
        public bool Exists { get; set; }
        public string Text { get; set; }
        public JObject Root { get; set; }
        public List<JObject> Models { get; set; }
    }

    internal sealed class Snapshot
    {
        public ConfigSnapshot Config { get; set; }
        public CatalogSnapshot Catalog { get; set; }
        public string MappingPath { get; set; }
        public MappingFile Mapping { get; set; }
    }

    internal sealed class ResolvedProviders
    {
        public List<ProviderInfo> List { get; set; }
        public Dictionary<string, ProviderInfo> ById { get; set; }
        public List<KeyValuePair<string, TomlTable>> CustomTables { get; set; }
        public HashSet<string> CustomTableIds { get; set; }
        public List<string> CustomIds { get; set; }
        public string ActiveProvider { get; set; }
        public string ActiveModel { get; set; }
    }

    internal sealed class ProviderPreparation
    {
        public string Id { get; set; }
        public bool CreateTable { get; set; }
        public Dictionary<string, object> Updates { get; set; }
        public List<string> Removals { get; set; } = new List<string>();
    }

    internal sealed class FileChange
    {
        public string FilePath { get; set; }
        public string Text { get; set; }
    }

    internal sealed class CatalogEntryRef
    {
        public string Slug { get; set; }
        public JObject Entry { get; set; }
    }

    public sealed class CodexStore
    {
        internal const string GatewayProviderId = "codex_gateway";
        // Keep the provider label identical to the official one so Codex's own UI
        // does not show the local gateway as a third-party provider.
        internal const string GatewayProviderName = "OpenAI";

        private GatewayServer _gateway;
        private readonly object _gatewayLock = new object();

        public string CodexHome { get; }
        public string ConfigPath { get; }
        public string BackupDir { get; }

        public CodexStore(string codexHome = null)
        {
            CodexHome = Path.GetFullPath(!string.IsNullOrWhiteSpace(codexHome) ? codexHome : DefaultCodexHome());
            ConfigPath = Path.Combine(CodexHome, "config.toml");
            BackupDir = Path.Combine(CodexHome, "model-manager-backup");
        }

        public static string DefaultCodexHome()
        {
            var configured = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (!string.IsNullOrWhiteSpace(configured)) return configured.Trim();
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(profile)) profile = Environment.GetEnvironmentVariable("USERPROFILE") ?? "";
            if (string.IsNullOrWhiteSpace(profile)) profile = Environment.CurrentDirectory;
            return Path.Combine(profile, ".codex");
        }

        // ---------- generic helpers ----------

        private static string ReadOptionalText(string filePath, out bool exists)
        {
            try
            {
                var text = File.ReadAllText(filePath, Encoding.UTF8);
                exists = true;
                if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
                return text;
            }
            catch (FileNotFoundException)
            {
                exists = false;
                return "";
            }
            catch (DirectoryNotFoundException)
            {
                exists = false;
                return "";
            }
        }

        private static void WriteAtomic(string filePath, string text)
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            var temporary = Path.Combine(
                directory ?? "",
                "." + Path.GetFileName(filePath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(temporary, text, new UTF8Encoding(false));
            try
            {
                if (File.Exists(filePath))
                {
                    try
                    {
                        File.Replace(temporary, filePath, null);
                    }
                    catch
                    {
                        File.Copy(temporary, filePath, true);
                        File.Delete(temporary);
                    }
                }
                else
                {
                    File.Move(temporary, filePath);
                }
            }
            catch
            {
                if (File.Exists(temporary)) File.Delete(temporary);
                throw;
            }
        }

        private static string PathForConfig(string filePath)
        {
            return Path.GetFullPath(filePath).Replace('\\', '/');
        }

        private static string ResolveCatalogPath(string value, string codexHome)
        {
            if (string.IsNullOrWhiteSpace(value)) return Path.Combine(codexHome, "models.json");
            var trimmed = value.Trim();
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (trimmed == "~") return Path.Combine(home, "models.json");
            if (trimmed.StartsWith("~/") || trimmed.StartsWith("~\\")) return Path.Combine(home, trimmed.Substring(2));
            if (Path.IsPathRooted(trimmed)) return Path.GetFullPath(trimmed);
            return Path.GetFullPath(Path.Combine(codexHome, trimmed));
        }

        private static string MaskToken(string token)
        {
            if (token.Length < 8) return "••••••••";
            return "••••••••" + token.Substring(token.Length - 4);
        }

        private static int EffortRank(string effort)
        {
            var index = Array.IndexOf(StoreConstants.EffortSequence, effort);
            return index >= 0 ? index : StoreConstants.EffortSequence.Length;
        }

        public static List<string> SortEfforts(IEnumerable<string> efforts)
        {
            var unique = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<string>();
            if (efforts != null)
            {
                foreach (var raw in efforts)
                {
                    if (raw == null) continue;
                    var value = raw.Trim();
                    if (value.Length > 0 && unique.Add(value)) result.Add(value);
                }
            }
            result.Sort((left, right) =>
            {
                var rank = EffortRank(left).CompareTo(EffortRank(right));
                return rank != 0 ? rank : string.Compare(left, right, StringComparison.Ordinal);
            });
            return result;
        }

        private static string Trimmed(string value)
        {
            return value == null ? "" : value.Trim();
        }

        // ---------- configuration reading ----------

        private static string TomlString(TomlTable table, string key)
        {
            if (table == null) return null;
            object value;
            if (!table.TryGetValue(key, out value)) return null;
            return value as string;
        }

        private static long? TomlLong(TomlTable table, string key)
        {
            if (table == null) return null;
            object value;
            if (!table.TryGetValue(key, out value) || value == null) return null;
            if (value is long longValue) return longValue;
            if (value is int intValue) return intValue;
            return null;
        }

        private ConfigSnapshot ReadConfig()
        {
            bool exists;
            var text = ReadOptionalText(ConfigPath, out exists);
            if (!exists)
            {
                return new ConfigSnapshot
                {
                    Path = ConfigPath,
                    Exists = false,
                    Text = "",
                    Table = new TomlTable(),
                };
            }
            TomlTable table;
            try
            {
                var document = Toml.Parse(text);
                if (document.HasErrors)
                {
                    var diagnostic = document.Diagnostics.Count > 0 ? document.Diagnostics[0].ToString() : "";
                    throw new ManagerException("config.toml 解析失败：" + diagnostic.Trim());
                }
                table = document.ToModel();
            }
            catch (ManagerException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new ManagerException("config.toml 解析失败：" + exception.Message);
            }
            return new ConfigSnapshot { Path = ConfigPath, Exists = true, Text = text, Table = table };
        }

        private CatalogSnapshot ReadCatalog(string filePath, bool configured)
        {
            bool exists;
            var text = ReadOptionalText(filePath, out exists);
            if (!exists)
            {
                return new CatalogSnapshot
                {
                    Path = filePath,
                    Configured = configured,
                    Exists = false,
                    Text = "",
                    Root = new JObject(),
                    Models = new List<JObject>(),
                };
            }
            JObject root;
            try
            {
                root = JObject.Parse(text);
            }
            catch (Exception exception)
            {
                throw new ManagerException("模型目录解析失败：" + exception.Message);
            }
            var array = root["models"] as JArray;
            if (array == null) throw new ManagerException("模型目录缺少 models 数组");
            var models = new List<JObject>();
            foreach (var token in array)
            {
                var entry = token as JObject;
                if (entry != null) models.Add(entry);
            }
            return new CatalogSnapshot
            {
                Path = filePath,
                Configured = configured,
                Exists = true,
                Text = text,
                Root = root,
                Models = models,
            };
        }

        private MappingFile ReadMapping(string filePath)
        {
            var fileText = ReadOptionalText(filePath, out _);
            try
            {
                var mapping = JsonConvert.DeserializeObject<MappingFile>(fileText, JsonDefaults.FileSettings);
                if (mapping == null) throw new JsonException("empty");
                if (mapping.Providers == null) mapping.Providers = new Dictionary<string, string>();
                mapping.Version = 1;
                return mapping;
            }
            catch
            {
                return new MappingFile();
            }
        }

        private Snapshot ReadSnapshot()
        {
            var config = ReadConfig();
            var rawCatalog = Trimmed(TomlString(config.Table, "model_catalog_json"));
            var catalogPath = ResolveCatalogPath(rawCatalog, CodexHome);
            var catalog = ReadCatalog(catalogPath, rawCatalog.Length > 0);
            var mappingPath = Path.Combine(CodexHome, ".codex-model-manager.json");
            var mapping = ReadMapping(mappingPath);
            return new Snapshot
            {
                Config = config,
                Catalog = catalog,
                MappingPath = mappingPath,
                Mapping = mapping,
            };
        }

        // ---------- JSON helpers ----------

        private static string JString(JToken token)
        {
            if (token == null) return null;
            if (token.Type != JTokenType.String) return null;
            return token.Value<string>();
        }

        private static bool TryJLong(JToken token, out long value)
        {
            value = 0;
            if (token == null) return false;
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float) return false;
            try
            {
                value = token.Value<long>();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static JArray StringArray(IEnumerable<string> values)
        {
            var array = new JArray();
            foreach (var value in values) array.Add(value);
            return array;
        }

        private static bool HasPromptFields(JObject entry)
        {
            var instructions = JString(entry["base_instructions"]);
            return (!string.IsNullOrWhiteSpace(instructions)) || entry["model_messages"] is JObject;
        }

        private static void CopyPromptFields(JObject entry, JObject seed)
        {
            var copied = false;
            if (seed != null)
            {
                var instructions = JString(seed["base_instructions"]);
                if (!string.IsNullOrWhiteSpace(instructions))
                {
                    entry["base_instructions"] = instructions;
                    copied = true;
                }
                var messages = seed["model_messages"] as JObject;
                if (messages != null)
                {
                    entry["model_messages"] = messages.DeepClone();
                    copied = true;
                }
            }
            if (!copied) entry["base_instructions"] = StoreConstants.FallbackBaseInstructions;
        }

        private static List<string> ReadInputModalities(JObject entry)
        {
            var result = new List<string>();
            var array = entry["input_modalities"] as JArray;
            if (array == null) return result;
            foreach (var token in array)
            {
                if (token.Type == JTokenType.String) result.Add(token.Value<string>());
            }
            return result;
        }

        // ---------- models ----------

        private static ModelFacts FactsFromEntry(JObject entry, string preferredEffort = null)
        {
            var efforts = new List<string>();
            var levels = entry["supported_reasoning_levels"] as JArray;
            if (levels != null)
            {
                foreach (var token in levels)
                {
                    if (token.Type == JTokenType.String)
                    {
                        efforts.Add(token.Value<string>());
                    }
                    else if (token is JObject levelObject)
                    {
                        var effort = JString(levelObject["effort"]);
                        if (!string.IsNullOrWhiteSpace(effort)) efforts.Add(effort);
                    }
                }
            }
            var sorted = SortEfforts(efforts);
            var reasoning = sorted.Count > 0;
            var rawDefault = Trimmed(JString(entry["default_reasoning_level"]));
            var defaultEffort = "";
            if (reasoning)
            {
                if (!string.IsNullOrWhiteSpace(preferredEffort) && sorted.Contains(preferredEffort)) defaultEffort = preferredEffort;
                else if (rawDefault.Length > 0 && sorted.Contains(rawDefault)) defaultEffort = rawDefault;
                else defaultEffort = sorted[0];
            }
            long contextWindow;
            if (!TryJLong(entry["context_window"], out contextWindow) || contextWindow <= 0) contextWindow = 0;
            var modalities = ReadInputModalities(entry);
            return new ModelFacts
            {
                Reasoning = reasoning,
                Efforts = sorted,
                DefaultEffort = defaultEffort,
                ContextWindow = contextWindow,
                ImageInput = modalities.Contains("image"),
            };
        }

        private static long NextPriority(IEnumerable<JObject> models)
        {
            var priorities = new List<long>();
            foreach (var model in models)
            {
                long value;
                if (TryJLong(model["priority"], out value)) priorities.Add(value);
            }
            return priorities.Count > 0 ? priorities.Max() + 1 : models.Count() + 1;
        }

        private static string EffortDescription(string effort)
        {
            string description;
            return StoreConstants.EffortDescriptions.TryGetValue(effort, out description) ? description : effort;
        }

        private static JObject NewCatalogEntry(
            string slug,
            string displayName,
            ModelFacts facts,
            long priority,
            JObject promptSeed)
        {
            var levels = new JArray();
            foreach (var effort in facts.Efforts)
            {
                levels.Add(new JObject
                {
                    ["effort"] = effort,
                    ["description"] = EffortDescription(effort),
                });
            }
            var modalities = new JArray();
            modalities.Add("text");
            if (facts.ImageInput) modalities.Add("image");

            var entry = new JObject
            {
                ["slug"] = slug,
                ["prefer_websockets"] = false,
                ["support_verbosity"] = true,
                ["default_verbosity"] = "low",
                ["apply_patch_tool_type"] = "freeform",
                ["web_search_tool_type"] = "text",
                ["input_modalities"] = modalities,
                ["supports_image_detail_original"] = facts.ImageInput,
                ["truncation_policy"] = new JObject { ["mode"] = "tokens", ["limit"] = 10000 },
                ["supports_parallel_tool_calls"] = true,
                ["tool_mode"] = JValue.CreateNull(),
                ["multi_agent_version"] = "v2",
                ["use_responses_lite"] = false,
                ["include_skills_usage_instructions"] = false,
                ["auto_review_model_override"] = JValue.CreateNull(),
                ["context_window"] = facts.ContextWindow,
                ["max_context_window"] = facts.ContextWindow,
                ["effective_context_window_percent"] = 95,
                ["auto_compact_token_limit"] = JValue.CreateNull(),
                ["comp_hash"] = "3000",
                ["reasoning_summary_format"] = "experimental",
                ["default_reasoning_summary"] = "none",
                ["display_name"] = displayName,
                ["description"] = displayName,
                ["supported_reasoning_levels"] = levels,
                ["shell_type"] = "shell_command",
                ["visibility"] = "list",
                ["minimal_client_version"] = "0.164.0",
                ["supported_in_api"] = true,
                ["availability_nux"] = JValue.CreateNull(),
                ["upgrade"] = JValue.CreateNull(),
                ["priority"] = priority,
                ["experimental_supported_tools"] = new JArray(),
                ["supports_search_tool"] = false,
                ["default_service_tier"] = JValue.CreateNull(),
                ["supports_reasoning_summaries"] = facts.Reasoning,
            };
            CopyPromptFields(entry, promptSeed);
            if (facts.Reasoning) entry["default_reasoning_level"] = facts.DefaultEffort;
            return entry;
        }

        private static void ApplyFactsToEntry(JObject entry, ModelFacts facts)
        {
            var descriptions = new Dictionary<string, string>();
            var previousLevels = entry["supported_reasoning_levels"] as JArray;
            if (previousLevels != null)
            {
                foreach (var token in previousLevels)
                {
                    var level = token as JObject;
                    if (level == null) continue;
                    var effort = JString(level["effort"]);
                    var levelDescription = JString(level["description"]);
                    if (!string.IsNullOrWhiteSpace(effort) && levelDescription != null) descriptions[effort] = levelDescription;
                }
            }
            entry["context_window"] = facts.ContextWindow;
            entry["max_context_window"] = facts.ContextWindow;
            entry["supports_image_detail_original"] = facts.ImageInput;
            var previousModalities = ReadInputModalities(entry);
            var modalities = new List<string> { "text" };
            foreach (var modality in previousModalities)
            {
                if (modality != "text" && modality != "image" && !modalities.Contains(modality)) modalities.Add(modality);
            }
            if (facts.ImageInput) modalities.Add("image");
            entry["input_modalities"] = StringArray(modalities);

            var description = JString(entry["description"]);
            if (string.IsNullOrWhiteSpace(description))
            {
                entry["description"] = JString(entry["display_name"]) ?? JString(entry["slug"]) ?? "";
            }
            var shellType = JString(entry["shell_type"]);
            if (string.IsNullOrWhiteSpace(shellType)) entry["shell_type"] = "shell_command";
            var visibility = JString(entry["visibility"]);
            if (string.IsNullOrWhiteSpace(visibility)) entry["visibility"] = "list";

            if (facts.Reasoning)
            {
                var levels = new JArray();
                foreach (var effort in facts.Efforts)
                {
                    string preserved;
                    levels.Add(new JObject
                    {
                        ["effort"] = effort,
                        ["description"] = descriptions.TryGetValue(effort, out preserved) ? preserved : EffortDescription(effort),
                    });
                }
                entry["supported_reasoning_levels"] = levels;
                entry["default_reasoning_level"] = facts.DefaultEffort;
                if (entry["supports_reasoning_summaries"] == null || entry["supports_reasoning_summaries"].Type != JTokenType.Boolean)
                {
                    entry["supports_reasoning_summaries"] = true;
                }
            }
            else
            {
                entry["supported_reasoning_levels"] = new JArray();
                entry.Remove("default_reasoning_level");
            }
            if (!HasPromptFields(entry)) entry["base_instructions"] = StoreConstants.FallbackBaseInstructions;
        }

        // ---------- providers ----------

        private static ProviderInfo ProviderInfoFromTable(string id, TomlTable table)
        {
            var token = TomlString(table, "experimental_bearer_token");
            var env = Trimmed(TomlString(table, "env_key"));
            var tokenValue = !string.IsNullOrEmpty(token) ? token : null;
            return new ProviderInfo
            {
                Id = id,
                Name = Trimmed(TomlString(table, "name")).Length > 0 ? Trimmed(TomlString(table, "name")) : id,
                BaseUrl = Trimmed(TomlString(table, "base_url")),
                WireApi = Trimmed(TomlString(table, "wire_api")).Length > 0 ? Trimmed(TomlString(table, "wire_api")) : "responses",
                AuthMode = env.Length > 0 ? "env" : "apiKey",
                EnvKey = env.Length > 0 ? env : null,
                HasToken = tokenValue != null,
                TokenMasked = tokenValue != null ? MaskToken(tokenValue) : null,
                Builtin = false,
                Gateway = id == GatewayProviderId,
            };
        }

        private static ProviderInfo BuiltinProviderInfo(string id)
        {
            return new ProviderInfo
            {
                Id = id,
                Name = StoreConstants.BuiltinProviderNames.ContainsKey(id) ? StoreConstants.BuiltinProviderNames[id] : id,
                BaseUrl = "",
                WireApi = "responses",
                AuthMode = "builtin",
                EnvKey = null,
                HasToken = false,
                TokenMasked = null,
                Builtin = true,
            };
        }

        private static ResolvedProviders ResolveProviders(Snapshot snapshot)
        {
            var customTables = new List<KeyValuePair<string, TomlTable>>();
            object rawProviders;
            var providerTable = snapshot.Config.Table.TryGetValue("model_providers", out rawProviders)
                ? rawProviders as TomlTable
                : null;
            if (providerTable != null)
            {
                foreach (var pair in providerTable)
                {
                    var table = pair.Value as TomlTable;
                    if (table != null) customTables.Add(new KeyValuePair<string, TomlTable>(pair.Key, table));
                }
            }

            var activeProvider = Trimmed(TomlString(snapshot.Config.Table, "model_provider"));
            if (activeProvider.Length == 0) activeProvider = "openai";
            var activeModel = Trimmed(TomlString(snapshot.Config.Table, "model"));
            var list = new List<ProviderInfo>();
            foreach (var pair in customTables) list.Add(ProviderInfoFromTable(pair.Key, pair.Value));
            if (!list.Any(provider => provider.Id == "openai")) list.Add(BuiltinProviderInfo("openai"));
            if (StoreConstants.ReservedProviderIds.Contains(activeProvider)
                && !customTables.Any(pair => pair.Key == activeProvider)
                && !list.Any(provider => provider.Id == activeProvider))
            {
                list.Add(BuiltinProviderInfo(activeProvider));
            }
            if (!list.Any(provider => provider.Id == activeProvider)
                && !StoreConstants.ReservedProviderIds.Contains(activeProvider))
            {
                list.Add(new ProviderInfo
                {
                    Id = activeProvider,
                    Name = activeProvider,
                    BaseUrl = "",
                    WireApi = "responses",
                    AuthMode = "apiKey",
                    EnvKey = null,
                    HasToken = false,
                    TokenMasked = null,
                    Builtin = false,
                });
            }
            var byId = new Dictionary<string, ProviderInfo>();
            foreach (var provider in list) byId[provider.Id] = provider;
            var customIds = list.Where(provider => !provider.Builtin).Select(provider => provider.Id).ToList();
            var customIdsSet = new HashSet<string>(customTables.Select(pair => pair.Key), StringComparer.Ordinal);
            return new ResolvedProviders
            {
                List = list,
                ById = byId,
                CustomTables = customTables,
                CustomTableIds = customIdsSet,
                CustomIds = customIds,
                ActiveProvider = activeProvider,
                ActiveModel = activeModel,
            };
        }

        private static string FallbackProvider(
            string slug,
            MappingFile mapping,
            ResolvedProviders providers,
            bool isActiveModel)
        {
            string mapped;
            if (mapping.Providers.TryGetValue(slug, out mapped) && mapped != null && providers.ById.ContainsKey(mapped)) return mapped;
            if (isActiveModel && providers.ById.ContainsKey(providers.ActiveProvider)) return providers.ActiveProvider;
            if (providers.CustomIds.Count == 1) return providers.CustomIds[0];
            ProviderInfo activeInfo;
            if (providers.CustomIds.Count > 0
                && (!providers.ById.TryGetValue(providers.ActiveProvider, out activeInfo) || !activeInfo.Builtin))
            {
                return providers.ActiveProvider;
            }
            if (providers.CustomIds.Count > 0) return providers.CustomIds[0];
            if (providers.ById.ContainsKey(providers.ActiveProvider)) return providers.ActiveProvider;
            return providers.List.Count > 0 ? providers.List[0].Id : "openai";
        }

        private static MappingFile MaterializeMapping(
            IEnumerable<JObject> models,
            MappingFile mapping,
            ResolvedProviders providers)
        {
            var entries = SearchableModelEntries(models);
            var slugs = new HashSet<string>(entries.Select(entry => entry.Slug), StringComparer.Ordinal);
            var next = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                string mapped;
                if (mapping.Providers.TryGetValue(entry.Slug, out mapped) && mapped != null && providers.ById.ContainsKey(mapped))
                {
                    next[entry.Slug] = mapped;
                }
                else
                {
                    next[entry.Slug] = FallbackProvider(entry.Slug, mapping, providers, entry.Slug == providers.ActiveModel);
                }
            }
            foreach (var pair in mapping.Providers)
            {
                if (!slugs.Contains(pair.Key) || !providers.ById.ContainsKey(pair.Value)) continue;
                next[pair.Key] = pair.Value;
            }
            return new MappingFile { Version = 1, Providers = next, Gateway = mapping.Gateway ?? new GatewaySettings() };
        }

        private static List<CatalogEntryRef> SearchableModelEntries(IEnumerable<JObject> models)
        {
            var result = new List<CatalogEntryRef>();
            foreach (var entry in models)
            {
                var slug = Trimmed(JString(entry["slug"]));
                if (slug.Length > 0) result.Add(new CatalogEntryRef { Slug = slug, Entry = entry });
            }
            return result;
        }

        private static List<string> DeclaredEfforts(TomlTable config)
        {
            var result = new List<string>();
            object desktopValue;
            if (!config.TryGetValue("desktop", out desktopValue)) return result;
            var desktop = desktopValue as TomlTable;
            if (desktop == null) return result;
            object effortsValue;
            if (!desktop.TryGetValue("enabled-reasoning-efforts", out effortsValue)) return result;
            var efforts = effortsValue as TomlArray;
            if (efforts == null) return result;
            foreach (var item in efforts)
            {
                var text = item as string;
                if (!string.IsNullOrWhiteSpace(text)) result.Add(text.Trim());
            }
            return result;
        }

        // ---------- state ----------

        public ManagerState LoadState()
        {
            return BuildState(ReadSnapshot());
        }

        private ManagerState BuildState(Snapshot snapshot)
        {
            var providers = ResolveProviders(snapshot);
            var gatewaySettings = snapshot.Mapping.Gateway ?? new GatewaySettings();
            if (gatewaySettings.Port < 1024 || gatewaySettings.Port > 65535) gatewaySettings.Port = 8790;
            if (gatewaySettings.TimeoutSeconds < GatewaySettings.MinTimeoutSeconds || gatewaySettings.TimeoutSeconds > GatewaySettings.MaxTimeoutSeconds)
            {
                gatewaySettings.TimeoutSeconds = GatewaySettings.DefaultTimeoutSeconds;
            }
            var activeEffort = Trimmed(TomlString(snapshot.Config.Table, "model_reasoning_effort"));
            var models = new List<ModelInfo>();
            foreach (var item in SearchableModelEntries(snapshot.Catalog.Models))
            {
                var isActive = item.Slug == providers.ActiveModel;
                var facts = FactsFromEntry(item.Entry, isActive ? activeEffort : null);
                var providerId = FallbackProvider(item.Slug, snapshot.Mapping, providers, isActive);
                models.Add(new ModelInfo
                {
                    Slug = item.Slug,
                    DisplayName = Trimmed(JString(item.Entry["display_name"])).Length > 0
                        ? Trimmed(JString(item.Entry["display_name"]))
                        : item.Slug,
                    Reasoning = facts.Reasoning,
                    Efforts = facts.Efforts,
                    DefaultEffort = facts.DefaultEffort,
                    ContextWindow = facts.ContextWindow,
                    ImageInput = facts.ImageInput,
                    ProviderId = providerId,
                });
            }
            var effortChoices = new List<string>();
            effortChoices.AddRange(StoreConstants.DefaultEffortChoices);
            effortChoices.AddRange(DeclaredEfforts(snapshot.Config.Table));
            foreach (var model in models) effortChoices.AddRange(model.Efforts);

            var activeModelProvider = providers.ActiveModel.Length > 0
                ? (models.FirstOrDefault(model => model.Slug == providers.ActiveModel)?.ProviderId ?? providers.ActiveProvider)
                : providers.ActiveProvider;
            // While the gateway owns the active provider, model/provider drift is expected and harmless.
            if (gatewaySettings.Enabled && providers.ActiveProvider == GatewayProviderId)
            {
                activeModelProvider = GatewayProviderId;
            }

            return new ManagerState
            {
                CodexHome = CodexHome,
                ConfigPath = ConfigPath,
                CatalogPath = snapshot.Catalog.Path,
                CatalogConfigured = snapshot.Catalog.Configured,
                ConfigExists = snapshot.Config.Exists,
                CatalogExists = snapshot.Catalog.Exists,
                Models = models,
                Providers = providers.List,
                ActiveModel = providers.ActiveModel,
                ActiveProvider = providers.ActiveProvider,
                ActiveModelProvider = activeModelProvider,
                ActiveEffort = activeEffort,
                EffortChoices = SortEfforts(effortChoices),
                Gateway = new GatewayState
                {
                    Enabled = gatewaySettings.Enabled,
                    Port = gatewaySettings.Port,
                    AutoStart = gatewaySettings.AutoStart,
                    TimeoutSeconds = gatewaySettings.TimeoutSeconds,
                    Running = _gateway != null && _gateway.Running,
                    BaseUrl = "http://127.0.0.1:" + gatewaySettings.Port + "/v1",
                    Error = _gateway == null ? null : _gateway.Error,
                },
            };
        }

        // ---------- saving ----------

        private void BackupExisting(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return;
                Directory.CreateDirectory(BackupDir);
                File.Copy(filePath, Path.Combine(BackupDir, Path.GetFileName(filePath) + ".bak"), true);
            }
            catch
            {
                // Backups are best-effort; commit still keeps in-memory copies for rollback.
            }
        }

        private void Commit(IList<FileChange> changes)
        {
            var unique = new List<FileChange>();
            foreach (var change in changes)
            {
                if (change == null || string.IsNullOrEmpty(change.FilePath)) continue;
                if (unique.Any(existing => existing.FilePath == change.FilePath)) continue;
                unique.Add(change);
            }
            var originals = new List<Tuple<FileChange, bool, string>>();
            foreach (var change in unique)
            {
                bool existed;
                var original = ReadOptionalText(change.FilePath, out existed);
                originals.Add(Tuple.Create(change, existed, original));
                if (existed) BackupExisting(change.FilePath);
            }
            try
            {
                foreach (var change in unique) WriteAtomic(change.FilePath, change.Text);
            }
            catch (Exception exception)
            {
                var rollbackErrors = new List<string>();
                foreach (var original in originals)
                {
                    try
                    {
                        if (original.Item2) WriteAtomic(original.Item1.FilePath, original.Item3);
                        else if (File.Exists(original.Item1.FilePath)) File.Delete(original.Item1.FilePath);
                    }
                    catch (Exception rollbackError)
                    {
                        rollbackErrors.Add(rollbackError.Message);
                    }
                }
                var suffix = rollbackErrors.Count > 0 ? "；回滚失败：" + string.Join("；", rollbackErrors) : "";
                throw new ManagerException("写入配置失败：" + exception.Message + suffix);
            }
        }

        private static string ValidateBaseUrl(string value)
        {
            var trimmed = Trimmed(value);
            if (trimmed.Length == 0) throw new ManagerException("请填写 Base URL");
            Uri parsed;
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out parsed))
            {
                throw new ManagerException("Base URL 格式不正确");
            }
            if (!string.Equals(parsed.Scheme, "http", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(parsed.Scheme, "https", StringComparison.OrdinalIgnoreCase))
            {
                throw new ManagerException("Base URL 需要以 http:// 或 https:// 开头");
            }
            return trimmed;
        }

        private static string ValidateEnvKey(string value)
        {
            var trimmed = Trimmed(value);
            if (trimmed.Length == 0) throw new ManagerException("请填写环境变量名");
            if (!Regex.IsMatch(trimmed, "^[A-Za-z_][A-Za-z0-9_]*$")) throw new ManagerException("环境变量名格式不正确");
            return trimmed;
        }

        private static string ValidateApiKey(string value)
        {
            var trimmed = Trimmed(value);
            if (Regex.IsMatch(trimmed, @"[\s\u0000-\u001F\u007F]")) throw new ManagerException("API Key 不能包含空白或控制字符");
            return trimmed;
        }

        private static string SlugifyProvider(string value)
        {
            if (value == null) return "";
            var normalized = value.Normalize(NormalizationForm.FormKD);
            var builder = new StringBuilder();
            foreach (var character in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                {
                    builder.Append(character);
                }
            }
            var lower = builder.ToString().ToLowerInvariant();
            var slug = Regex.Replace(lower, "[^a-z0-9]+", "-").Trim('-');
            return slug.Length > 48 ? slug.Substring(0, 48) : slug;
        }

        private ProviderPreparation PrepareProvider(
            Snapshot snapshot,
            ResolvedProviders providers,
            ProviderInput input)
        {
            input = input ?? new ProviderInput();
            var requestedId = Trimmed(input.Id);
            if (!input.IsNew
                && StoreConstants.ReservedProviderIds.Contains(requestedId)
                && !providers.CustomTableIds.Contains(requestedId))
            {
                return new ProviderPreparation
                {
                    Id = requestedId,
                    CreateTable = false,
                    Updates = null,
                    Removals = new List<string>(),
                };
            }

            var baseUrl = ValidateBaseUrl(input.BaseUrl);
            var existingTable = !input.IsNew && providers.CustomTableIds.Contains(requestedId)
                ? providers.CustomTables.First(pair => pair.Key == requestedId).Value
                : null;

            string id;
            if (input.IsNew || requestedId.Length == 0)
            {
                var hostname = "";
                var parsed = new Uri(baseUrl);
                hostname = parsed.Host ?? "";
                var baseSlug = SlugifyProvider(input.Name);
                if (baseSlug.Length == 0) baseSlug = SlugifyProvider(hostname);
                if (baseSlug.Length == 0) baseSlug = "provider";
                var candidate = baseSlug;
                var counter = 2;
                while (providers.CustomTableIds.Contains(candidate) || StoreConstants.ReservedProviderIds.Contains(candidate))
                {
                    candidate = baseSlug + "-" + counter.ToString(CultureInfo.InvariantCulture);
                    counter++;
                }
                id = candidate;
            }
            else
            {
                id = requestedId;
            }

            var fallbackName = id;
            if (existingTable != null)
            {
                var existingName = Trimmed(TomlString(existingTable, "name"));
                if (existingName.Length > 0) fallbackName = existingName;
            }
            var name = Trimmed(input.Name);
            if (name.Length == 0)
            {
                name = new Uri(baseUrl).Host ?? "";
                if (name.Length == 0) name = fallbackName;
            }

            var updates = new Dictionary<string, object>
            {
                { "name", name },
                { "base_url", baseUrl },
            };
            var removals = new List<string>();
            var writesNewTable = existingTable == null;
            if (writesNewTable || Trimmed(TomlString(existingTable, "wire_api")).Length == 0)
            {
                updates["wire_api"] = "responses";
            }

            if (input.AuthMode == "env")
            {
                updates["env_key"] = ValidateEnvKey(input.EnvKey);
                removals.Add("experimental_bearer_token");
            }
            else
            {
                removals.Add("env_key");
                var apiKey = ValidateApiKey(input.ApiKey);
                if (apiKey.Length > 0) updates["experimental_bearer_token"] = apiKey;
                else if (input.ClearToken) removals.Add("experimental_bearer_token");
            }

            return new ProviderPreparation
            {
                Id = id,
                CreateTable = writesNewTable,
                Updates = updates,
                Removals = writesNewTable ? new List<string>() : removals,
            };
        }

        private static void TopLevelActivation(
            string slug,
            string providerId,
            ModelFacts facts,
            bool customProvider,
            out Dictionary<string, object> updates,
            out List<string> removals)
        {
            updates = new Dictionary<string, object>
            {
                { "model", slug },
                { "model_provider", providerId },
                { "model_context_window", facts.ContextWindow },
            };
            removals = new List<string>();
            if (facts.Reasoning) updates["model_reasoning_effort"] = facts.DefaultEffort;
            else removals.Add("model_reasoning_effort");
            if (customProvider)
            {
                updates["preferred_auth_method"] = "apikey";
                updates["forced_login_method"] = "api";
            }
        }

        private static string JsonCatalogText(JObject root, string originalText)
        {
            if (string.IsNullOrEmpty(originalText)) return root.ToString(Formatting.Indented) + "\n";
            var pretty = originalText.Contains("\n") && originalText.Trim().Split('\n').Length > 1;
            var text = root.ToString(pretty ? Formatting.Indented : Formatting.None);
            text = text.Replace("\r\n", "\n").Replace("\r", "\n");
            if (originalText.Contains("\r\n")) text = text.Replace("\n", "\r\n");
            if (originalText.EndsWith("\n")) text += originalText.Contains("\r\n") ? "\r\n" : "\n";
            return text;
        }

        private static string MappingText(MappingFile mapping)
        {
            return JsonConvert.SerializeObject(mapping, JsonDefaults.FileSettings) + "\n";
        }

        private static void ValidateConfigText(string text, string context)
        {
            try
            {
                var document = Toml.Parse(text);
                if (document.HasErrors)
                {
                    var diagnostic = document.Diagnostics.Count > 0 ? document.Diagnostics[0].ToString() : "";
                    throw new ManagerException(context + "：" + diagnostic.Trim());
                }
            }
            catch (ManagerException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new ManagerException(context + "：" + exception.Message);
            }
        }

        private static void ValidateCatalogText(string text)
        {
            try
            {
                var parsed = JToken.Parse(text) as JObject;
                if (parsed == null || !(parsed["models"] is JArray))
                {
                    throw new ManagerException("模型目录校验失败：缺少 models 数组");
                }
            }
            catch (ManagerException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new ManagerException("模型目录校验失败：" + exception.Message);
            }
        }

        public ManagerState SaveModel(SaveModelInput input)
        {
            input = input ?? new SaveModelInput();
            var snapshot = ReadSnapshot();
            var providers = ResolveProviders(snapshot);
            var catalogModels = snapshot.Catalog.Models;
            var originalSlug = string.IsNullOrWhiteSpace(input.OriginalSlug) ? null : input.OriginalSlug.Trim();
            var slug = Trimmed(input.Slug);
            if (slug.Length == 0) throw new ManagerException("请填写模型名");
            if (Regex.IsMatch(slug, @"[\r\n\t]")) throw new ManagerException("模型名不能包含换行或制表符");
            if (SearchableModelEntries(catalogModels).Any(entry => entry.Slug == slug && entry.Slug != originalSlug))
            {
                throw new ManagerException("已存在同名模型");
            }

            var displayName = Trimmed(input.DisplayName);
            if (displayName.Length == 0) displayName = slug;
            if (input.ContextWindow <= 0) throw new ManagerException("上下文大小需要是正整数");

            var efforts = input.Reasoning ? SortEfforts(input.Efforts) : new List<string>();
            var defaultEffort = "";
            if (input.Reasoning)
            {
                if (efforts.Count == 0) throw new ManagerException("请至少选择一个推理强度");
                defaultEffort = Trimmed(input.DefaultEffort);
                if (!efforts.Contains(defaultEffort)) throw new ManagerException("默认推理强度必须在可用强度中");
            }
            var facts = new ModelFacts
            {
                Reasoning = input.Reasoning,
                Efforts = efforts,
                DefaultEffort = defaultEffort,
                ContextWindow = input.ContextWindow,
                ImageInput = input.ImageInput,
            };

            var wasActive = originalSlug != null && providers.ActiveModel == originalSlug;
            var activeBefore = providers.ActiveModel.Length > 0;
            var activate = input.Activate || wasActive || !activeBefore;

            var provider = PrepareProvider(snapshot, providers, input.Provider);
            var nextMapping = MaterializeMapping(catalogModels, snapshot.Mapping, providers);
            nextMapping.Providers[slug] = provider.Id;
            if (originalSlug != null && originalSlug != slug) nextMapping.Providers.Remove(originalSlug);

            var existingIndex = -1;
            if (originalSlug != null)
            {
                existingIndex = catalogModels.FindIndex(entry => Trimmed(JString(entry["slug"])) == originalSlug);
                if (existingIndex < 0) throw new ManagerException("模型不存在或已被移除");
            }

            JObject entry;
            if (existingIndex >= 0)
            {
                entry = catalogModels[existingIndex];
                entry["slug"] = slug;
                entry["display_name"] = displayName;
                ApplyFactsToEntry(entry, facts);
            }
            else
            {
                var promptSeed = catalogModels.FirstOrDefault(HasPromptFields);
                entry = NewCatalogEntry(slug, displayName, facts, NextPriority(catalogModels), promptSeed);
                catalogModels.Add(entry);
            }
            var modelsArray = new JArray();
            foreach (var model in catalogModels) modelsArray.Add(model);
            snapshot.Catalog.Root["models"] = modelsArray;

            var configText = snapshot.Config.Text;
            if (!snapshot.Catalog.Configured)
            {
                configText = TomlPatch.PatchTopLevel(
                    configText,
                    new Dictionary<string, object> { { "model_catalog_json", PathForConfig(snapshot.Catalog.Path) } });
            }

            var customProvider = !StoreConstants.ReservedProviderIds.Contains(provider.Id)
                || providers.CustomTableIds.Contains(provider.Id);
            if (provider.CreateTable || provider.Updates != null)
            {
                configText = TomlPatch.PatchTable(
                    configText,
                    new List<string> { "model_providers", provider.Id },
                    provider.Updates ?? new Dictionary<string, object>(),
                    provider.Removals);
            }

            if (activate)
            {
                Dictionary<string, object> activationUpdates;
                List<string> activationRemovals;
                TopLevelActivation(slug, ActivationProvider(snapshot, provider.Id), facts, customProvider, out activationUpdates, out activationRemovals);
                configText = TomlPatch.PatchTopLevel(configText, activationUpdates, activationRemovals);
            }

            ValidateConfigText(configText, "写入前的 config.toml 校验失败");
            var catalogText = JsonCatalogText(snapshot.Catalog.Root, snapshot.Catalog.Text);
            ValidateCatalogText(catalogText);

            Commit(new List<FileChange>
            {
                new FileChange { FilePath = snapshot.Catalog.Path, Text = catalogText },
                new FileChange { FilePath = ConfigPath, Text = configText },
                new FileChange { FilePath = snapshot.MappingPath, Text = MappingText(nextMapping) },
            });
            return LoadState();
        }

        public ManagerState ActivateModel(string slug)
        {
            var snapshot = ReadSnapshot();
            var providers = ResolveProviders(snapshot);
            var targetSlug = Trimmed(slug);
            var target = SearchableModelEntries(snapshot.Catalog.Models).FirstOrDefault(entry => entry.Slug == targetSlug);
            if (target == null) throw new ManagerException("模型不存在或已被移除");
            var preferred = providers.ActiveModel == targetSlug
                ? Trimmed(TomlString(snapshot.Config.Table, "model_reasoning_effort"))
                : null;
            var facts = FactsFromEntry(target.Entry, preferred);
            var providerId = FallbackProvider(
                targetSlug,
                snapshot.Mapping,
                providers,
                providers.ActiveModel == targetSlug);
            var customProvider = !StoreConstants.ReservedProviderIds.Contains(providerId)
                || providers.CustomTableIds.Contains(providerId);
            var configText = snapshot.Config.Text;
            if (!snapshot.Catalog.Configured)
            {
                configText = TomlPatch.PatchTopLevel(
                    configText,
                    new Dictionary<string, object> { { "model_catalog_json", PathForConfig(snapshot.Catalog.Path) } });
            }
            Dictionary<string, object> activationUpdates;
            List<string> activationRemovals;
            TopLevelActivation(targetSlug, ActivationProvider(snapshot, providerId), facts, customProvider, out activationUpdates, out activationRemovals);
            configText = TomlPatch.PatchTopLevel(configText, activationUpdates, activationRemovals);
            ValidateConfigText(configText, "写入前的 config.toml 校验失败");

            var nextMapping = MaterializeMapping(snapshot.Catalog.Models, snapshot.Mapping, providers);
            nextMapping.Providers[targetSlug] = providerId;
            Commit(new List<FileChange>
            {
                new FileChange { FilePath = ConfigPath, Text = configText },
                new FileChange { FilePath = snapshot.MappingPath, Text = MappingText(nextMapping) },
            });
            return LoadState();
        }

        // ---------- gateway ----------

        private static string ActivationProvider(Snapshot snapshot, string providerId)
        {
            var gateway = snapshot.Mapping.Gateway;
            return gateway != null && gateway.Enabled ? GatewayProviderId : providerId;
        }

        private static string ProviderToken(Snapshot snapshot, string providerId)
        {
            object raw;
            var providers = snapshot.Config.Table.TryGetValue("model_providers", out raw) ? raw as TomlTable : null;
            if (providers == null) return null;
            object entry;
            var table = providers.TryGetValue(providerId, out entry) ? entry as TomlTable : null;
            if (table == null) return null;
            var token = TomlString(table, "experimental_bearer_token");
            if (!string.IsNullOrWhiteSpace(token)) return token.Trim();
            var envKey = Trimmed(TomlString(table, "env_key"));
            if (envKey.Length == 0) return null;
            var value = Environment.GetEnvironmentVariable(envKey);
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        internal GatewayTarget ResolveGatewayTarget(string slug)
        {
            try
            {
                var target = Trimmed(slug);
                if (target.Length == 0) return null;
                var snapshot = ReadSnapshot();
                var providers = ResolveProviders(snapshot);
                var known = SearchableModelEntries(snapshot.Catalog.Models).Any(entry => entry.Slug == target);
                if (!known) return null;
                var providerId = FallbackProvider(target, snapshot.Mapping, providers, false);
                if (providerId == GatewayProviderId) return null;
                ProviderInfo info;
                if (!providers.ById.TryGetValue(providerId, out info)) return null;
                return new GatewayTarget
                {
                    ProviderId = providerId,
                    BaseUrl = info.BaseUrl,
                    Token = ProviderToken(snapshot, providerId),
                };
            }
            catch (Exception exception)
            {
                GatewayLog("resolve failed: " + exception.Message);
                return null;
            }
        }

        internal IList<GatewayModelInfo> ListGatewayModels()
        {
            var result = new List<GatewayModelInfo>();
            try
            {
                var snapshot = ReadSnapshot();
                var providers = ResolveProviders(snapshot);
                foreach (var entry in SearchableModelEntries(snapshot.Catalog.Models))
                {
                    var display = Trimmed(JString(entry.Entry["display_name"]));
                    result.Add(new GatewayModelInfo
                    {
                        Slug = entry.Slug,
                        DisplayName = display.Length > 0 ? display : entry.Slug,
                        ProviderId = FallbackProvider(entry.Slug, snapshot.Mapping, providers, false),
                    });
                }
            }
            catch (Exception exception)
            {
                GatewayLog("catalog failed: " + exception.Message);
            }
            return result;
        }

        private static void GatewayLog(string message)
        {
            try
            {
                var folder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CodexModelManager");
                Directory.CreateDirectory(folder);
                var file = Path.Combine(folder, "gateway.log");
                var info = new FileInfo(file);
                if (info.Exists && info.Length > 256 * 1024) File.Delete(file);
                File.AppendAllText(
                    file,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + "\r\n",
                    new UTF8Encoding(false));
            }
            catch
            {
                // Logging must never break a request.
            }
        }

        private void EnsureGateway(int port, int timeoutSeconds)
        {
            lock (_gatewayLock)
            {
                if (_gateway == null)
                {
                    _gateway = new GatewayServer(ResolveGatewayTarget, ListGatewayModels, GatewayLog);
                }
                _gateway.TimeoutSeconds = timeoutSeconds;
                if (_gateway.Running && _gateway.Port == port) return;
                _gateway.Start(port);
                if (_gateway.Error != null) GatewayLog(_gateway.Error);
            }
        }

        private void StopGateway()
        {
            lock (_gatewayLock)
            {
                if (_gateway != null) _gateway.Stop();
            }
        }

        /// <summary>Updates a previously saved gateway table to the current provider label.</summary>
        private void SyncGatewayProviderName(Snapshot snapshot)
        {
            object raw;
            var providers = snapshot.Config.Table.TryGetValue("model_providers", out raw) ? raw as TomlTable : null;
            if (providers == null) return;
            object entry;
            var table = providers.TryGetValue(GatewayProviderId, out entry) ? entry as TomlTable : null;
            if (table == null) return;
            if (Trimmed(TomlString(table, "name")) == GatewayProviderName) return;
            var configText = TomlPatch.PatchTable(
                snapshot.Config.Text,
                new List<string> { "model_providers", GatewayProviderId },
                new Dictionary<string, object> { { "name", GatewayProviderName } });
            ValidateConfigText(configText, "写入前的 config.toml 校验失败");
            Commit(new List<FileChange>
            {
                new FileChange { FilePath = ConfigPath, Text = configText },
            });
        }

        /// <summary>Starts the gateway when the saved settings ask for it.</summary>
        public bool StartGatewayFromSettings()
        {
            var snapshot = ReadSnapshot();
            var gateway = snapshot.Mapping.Gateway;
            if (gateway == null || !gateway.Enabled) return false;
            SyncGatewayProviderName(snapshot);
            EnsureGateway(
                gateway.Port >= 1024 && gateway.Port <= 65535 ? gateway.Port : 8790,
                gateway.TimeoutSeconds >= GatewaySettings.MinTimeoutSeconds && gateway.TimeoutSeconds <= GatewaySettings.MaxTimeoutSeconds
                    ? gateway.TimeoutSeconds
                    : GatewaySettings.DefaultTimeoutSeconds);
            return _gateway != null && _gateway.Running;
        }

        public GatewayState ApplyGateway(bool enabled, int port, bool autoStart, int timeoutSeconds)
        {
            if (port < 1024 || port > 65535) throw new ManagerException("端口需要在 1024 到 65535 之间");
            if (timeoutSeconds < GatewaySettings.MinTimeoutSeconds || timeoutSeconds > GatewaySettings.MaxTimeoutSeconds)
            {
                throw new ManagerException("超时时间需要在 " + GatewaySettings.MinTimeoutSeconds + " 到 " + GatewaySettings.MaxTimeoutSeconds + " 秒之间");
            }
            var snapshot = ReadSnapshot();
            var providers = ResolveProviders(snapshot);
            var mapping = MaterializeMapping(snapshot.Catalog.Models, snapshot.Mapping, providers);
            mapping.Gateway = new GatewaySettings { Enabled = enabled, Port = port, AutoStart = autoStart, TimeoutSeconds = timeoutSeconds };

            var configText = snapshot.Config.Text;
            if (!snapshot.Catalog.Configured)
            {
                configText = TomlPatch.PatchTopLevel(
                    configText,
                    new Dictionary<string, object> { { "model_catalog_json", PathForConfig(snapshot.Catalog.Path) } });
            }

            if (enabled)
            {
                configText = TomlPatch.PatchTable(
                    configText,
                    new List<string> { "model_providers", GatewayProviderId },
                    new Dictionary<string, object>
                    {
                        { "name", GatewayProviderName },
                        { "base_url", "http://127.0.0.1:" + port + "/v1" },
                        { "wire_api", "responses" },
                    },
                    new List<string>());
                configText = TomlPatch.PatchTopLevel(
                    configText,
                    new Dictionary<string, object>
                    {
                        { "model_provider", GatewayProviderId },
                        { "preferred_auth_method", "apikey" },
                        { "forced_login_method", "api" },
                    },
                    new List<string>());
            }
            else
            {
                var current = Trimmed(TomlString(snapshot.Config.Table, "model_provider"));
                if (current == GatewayProviderId && providers.ActiveModel.Length > 0)
                {
                    var restore = FallbackProvider(providers.ActiveModel, snapshot.Mapping, providers, false);
                    if (restore.Length > 0 && restore != GatewayProviderId)
                    {
                        configText = TomlPatch.PatchTopLevel(
                            configText,
                            new Dictionary<string, object> { { "model_provider", restore } },
                            new List<string>());
                    }
                }
            }

            ValidateConfigText(configText, "写入前的 config.toml 校验失败");
            Commit(new List<FileChange>
            {
                new FileChange { FilePath = ConfigPath, Text = configText },
                new FileChange { FilePath = snapshot.MappingPath, Text = MappingText(mapping) },
            });

            GatewayAutoStart.Apply(autoStart);
            if (enabled) EnsureGateway(port, timeoutSeconds);
            else StopGateway();
            return LoadState().Gateway;
        }

        public ManagerState RepairActiveProvider()
        {
            var snapshot = ReadSnapshot();
            var providers = ResolveProviders(snapshot);
            var activeModel = providers.ActiveModel;
            if (activeModel.Length == 0) throw new ManagerException("还没有设置当前模型");
            var target = SearchableModelEntries(snapshot.Catalog.Models).FirstOrDefault(entry => entry.Slug == activeModel);
            if (target == null) throw new ManagerException("当前模型不在模型目录中");

            var providerId = FallbackProvider(activeModel, snapshot.Mapping, providers, true);
            if (providerId == providers.ActiveProvider) return LoadState();
            var gatewaySettings = snapshot.Mapping.Gateway;
            if (gatewaySettings != null && gatewaySettings.Enabled) return LoadState();

            var preferred = Trimmed(TomlString(snapshot.Config.Table, "model_reasoning_effort"));
            var facts = FactsFromEntry(target.Entry, preferred.Length > 0 ? preferred : null);
            var customProvider = !StoreConstants.ReservedProviderIds.Contains(providerId)
                || providers.CustomTableIds.Contains(providerId);
            var configText = snapshot.Config.Text;
            if (!snapshot.Catalog.Configured)
            {
                configText = TomlPatch.PatchTopLevel(
                    configText,
                    new Dictionary<string, object> { { "model_catalog_json", PathForConfig(snapshot.Catalog.Path) } });
            }
            Dictionary<string, object> activationUpdates;
            List<string> activationRemovals;
            TopLevelActivation(activeModel, providerId, facts, customProvider, out activationUpdates, out activationRemovals);
            configText = TomlPatch.PatchTopLevel(configText, activationUpdates, activationRemovals);
            ValidateConfigText(configText, "写入前的 config.toml 校验失败");

            var nextMapping = MaterializeMapping(snapshot.Catalog.Models, snapshot.Mapping, providers);
            nextMapping.Providers[activeModel] = providerId;
            Commit(new List<FileChange>
            {
                new FileChange { FilePath = ConfigPath, Text = configText },
                new FileChange { FilePath = snapshot.MappingPath, Text = MappingText(nextMapping) },
            });
            return LoadState();
        }

        public ManagerState DeleteModel(string slug)
        {
            var snapshot = ReadSnapshot();
            var providers = ResolveProviders(snapshot);
            var targetSlug = Trimmed(slug);
            var catalogModels = snapshot.Catalog.Models;
            var index = catalogModels.FindIndex(entry => Trimmed(JString(entry["slug"])) == targetSlug);
            if (index < 0) throw new ManagerException("模型不存在或已被移除");
            if (catalogModels.Count <= 1) throw new ManagerException("至少保留一个模型");
            var wasActive = providers.ActiveModel == targetSlug;

            var nextMapping = MaterializeMapping(catalogModels, snapshot.Mapping, providers);
            nextMapping.Providers.Remove(targetSlug);
            var nextModels = catalogModels.Where((_, modelIndex) => modelIndex != index).ToList();
            var modelsArray = new JArray();
            foreach (var model in nextModels) modelsArray.Add(model);
            snapshot.Catalog.Root["models"] = modelsArray;

            var configText = snapshot.Config.Text;
            if (!snapshot.Catalog.Configured)
            {
                configText = TomlPatch.PatchTopLevel(
                    configText,
                    new Dictionary<string, object> { { "model_catalog_json", PathForConfig(snapshot.Catalog.Path) } });
            }
            if (wasActive)
            {
                var nextEntries = SearchableModelEntries(nextModels);
                var nextIndex = Math.Min(index, nextEntries.Count - 1);
                var next = nextEntries.Count > 0 ? nextEntries[Math.Max(0, nextIndex)] : null;
                if (next != null)
                {
                    var facts = FactsFromEntry(next.Entry);
                    var providerId = FallbackProvider(next.Slug, nextMapping, providers, false);
                    nextMapping.Providers[next.Slug] = providerId;
                    var customProvider = !StoreConstants.ReservedProviderIds.Contains(providerId)
                        || providers.CustomTableIds.Contains(providerId);
                    Dictionary<string, object> activationUpdates;
                    List<string> activationRemovals;
                    TopLevelActivation(next.Slug, ActivationProvider(snapshot, providerId), facts, customProvider, out activationUpdates, out activationRemovals);
                    configText = TomlPatch.PatchTopLevel(configText, activationUpdates, activationRemovals);
                }
            }

            ValidateConfigText(configText, "写入前的 config.toml 校验失败");
            var catalogText = JsonCatalogText(snapshot.Catalog.Root, snapshot.Catalog.Text);
            ValidateCatalogText(catalogText);
            Commit(new List<FileChange>
            {
                new FileChange { FilePath = snapshot.Catalog.Path, Text = catalogText },
                new FileChange { FilePath = ConfigPath, Text = configText },
                new FileChange { FilePath = snapshot.MappingPath, Text = MappingText(nextMapping) },
            });
            return LoadState();
        }
    }
}
