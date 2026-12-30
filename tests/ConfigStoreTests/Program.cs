using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Tomlyn;
using Tomlyn.Model;
using CodexModelManager.Backend;

namespace CodexModelManager.Tests
{
    internal sealed class Fixture
    {
        public string Root { get; set; }
        public CodexStore Store { get; set; }
        public string ConfigPath { get; set; }
        public string CatalogPath { get; set; }
        public string ConfigText { get; set; }
        public string CatalogText { get; set; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Root)) Directory.Delete(Root, true);
            }
            catch
            {
                // Temp cleanup is best-effort.
            }
        }
    }

    internal static class Program
    {
        private const string Secret = "sk-test-secret-12345678";
        private static readonly List<string> Failures = new List<string>();

        private static void Main()
        {
            var tests = new List<KeyValuePair<string, Action>>
            {
                Test("loads models, providers, active settings and masks the API key", LoadsState),
                Test("saving the active model updates config and catalog while preserving everything else", SaveActive),
                Test("saving an inactive model keeps the active model, then activation applies it", InactiveThenActivate),
                Test("adding a model creates provider, catalog entry and persistent mappings", AddModel),
                Test("provider credentials switch between environment variable and direct key", Credentials),
                Test("validation rejects bad input without changing either file", Validation),
                Test("deleting the active model activates a sibling and blocks deleting the last one", Delete),
                Test("a catalog path is added when missing, and the first model becomes active", MissingCatalogPath),
                Test("a model can be renamed without losing its provider mapping", Rename),
                Test("a model added to an empty catalog gets usable default instructions", EmptyCatalog),
                Test("provider drift after switching only the model is detected and repaired", ProviderDriftRepair),
                Test("gateway routing by model name and the settings toggle", GatewayToggle),
                Test("gateway forwards Codex identity headers instead of replacing them", GatewayHeaderForwarding),
                Test("TOML patch keeps comments, arrays, CRLF and quoted table names", TomlPatchTests),
            };
            foreach (var test in tests)
            {
                try
                {
                    test.Value();
                    Console.WriteLine("PASS " + test.Key);
                }
                catch (Exception exception)
                {
                    Failures.Add(test.Key + ": " + exception.Message);
                    Console.WriteLine("FAIL " + test.Key + ": " + exception.Message);
                }
            }
            if (Failures.Count > 0)
            {
                Console.WriteLine();
                Console.WriteLine(Failures.Count + " test(s) failed");
                Environment.ExitCode = 1;
                return;
            }
            Console.WriteLine();
            Console.WriteLine(tests.Count + " tests passed");
        }

        private static KeyValuePair<string, Action> Test(string name, Action action)
        {
            return new KeyValuePair<string, Action>(name, action);
        }

        private static void AssertEqual(object expected, object actual, string message = null)
        {
            if (Equals(expected, actual)) return;
            throw new Exception((message ?? "values differ") + ": expected " + Show(expected) + ", got " + Show(actual));
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void AssertFalse(bool condition, string message)
        {
            if (condition) throw new Exception(message);
        }

        private static void AssertContains(string text, string value, string message = null)
        {
            if (text != null && text.Contains(value)) return;
            throw new Exception((message ?? "text missing") + ": " + value);
        }

        private static string Show(object value)
        {
            if (value == null) return "<null>";
            if (value is string) return "\"" + value + "\"";
            return value.ToString();
        }

        private static void AssertThrows(Action action, string pattern)
        {
            try
            {
                action();
            }
            catch (ManagerException exception)
            {
                if (Regex.IsMatch(exception.Message, pattern)) return;
                throw new Exception("error message did not match " + pattern + ": " + exception.Message);
            }
            throw new Exception("expected a ManagerException");
        }

        private static JObject CatalogModel(string slug, string displayName, bool image, long priority)
        {
            var modalities = new JArray();
            modalities.Add("text");
            if (image) modalities.Add("image");
            return new JObject
            {
                ["slug"] = slug,
                ["prefer_websockets"] = false,
                ["support_verbosity"] = true,
                ["default_verbosity"] = "low",
                ["apply_patch_tool_type"] = "freeform",
                ["web_search_tool_type"] = "text",
                ["input_modalities"] = modalities,
                ["supports_image_detail_original"] = image,
                ["truncation_policy"] = new JObject { ["mode"] = "tokens", ["limit"] = 10000 },
                ["supports_parallel_tool_calls"] = true,
                ["tool_mode"] = JValue.CreateNull(),
                ["multi_agent_version"] = "v2",
                ["use_responses_lite"] = false,
                ["include_skills_usage_instructions"] = false,
                ["auto_review_model_override"] = JValue.CreateNull(),
                ["context_window"] = 1048576,
                ["max_context_window"] = 1048576,
                ["effective_context_window_percent"] = 95,
                ["auto_compact_token_limit"] = JValue.CreateNull(),
                ["comp_hash"] = "3000",
                ["reasoning_summary_format"] = "experimental",
                ["default_reasoning_summary"] = "none",
                ["display_name"] = displayName,
                ["description"] = "Test model",
                ["default_reasoning_level"] = "high",
                ["supported_reasoning_levels"] = new JArray
                {
                    new JObject { ["effort"] = "low", ["description"] = "LOW_DESCRIPTION" },
                    new JObject { ["effort"] = "high", ["description"] = "HIGH_DESCRIPTION" },
                    new JObject { ["effort"] = "max", ["description"] = "MAX_DESCRIPTION" },
                },
                ["shell_type"] = "shell_command",
                ["visibility"] = "list",
                ["minimal_client_version"] = "0.164.0",
                ["supported_in_api"] = true,
                ["availability_nux"] = JValue.CreateNull(),
                ["upgrade"] = JValue.CreateNull(),
                ["priority"] = priority,
                ["model_messages"] = new JObject { ["instructions_template"] = "keep this template" },
                ["experimental_supported_tools"] = new JArray(),
                ["supports_search_tool"] = slug == "deepseek-flash",
                ["default_service_tier"] = JValue.CreateNull(),
                ["supports_reasoning_summaries"] = true,
                ["base_instructions"] = slug == "deepseek-flash" ? "keep this instruction text" : "second instruction text",
            };
        }

        private static Fixture CreateFixture(bool oneModel = false, bool emptyActive = false, bool configWithoutCatalogKey = false)
        {
            var root = Path.Combine(Path.GetTempPath(), "codex-manager-cs-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var catalogPath = Path.Combine(root, "models.json");
            var configPath = Path.Combine(root, "config.toml");
            var catalog = new JArray();
            catalog.Add(CatalogModel("deepseek-flash", "DeepSeek-Flash", true, 1));
            if (!oneModel) catalog.Add(CatalogModel("deepseek-v4-pro", "DeepSeek-V4-Pro", false, 2));
            var rootObject = new JObject { ["models"] = catalog };
            var catalogText = rootObject.ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n";
            File.WriteAllText(catalogPath, catalogText, new UTF8Encoding(false));

            var lines = new List<string>
            {
                "# Codex configuration",
                "model = \"deepseek-flash\"",
                "model_provider = \"deepseek\"",
                "preferred_auth_method = \"apikey\"",
                "forced_login_method = \"api\"",
                "model_reasoning_effort = \"max\"",
                "show_raw_agent_reasoning = true",
                "notify = [",
                "  \"notify-message\",",
                "]",
            };
            if (!configWithoutCatalogKey) lines.Add("model_catalog_json = " + JsonConvert.SerializeObject(catalogPath));
            lines.AddRange(new[]
            {
                "",
                "[desktop]",
                "enabled-reasoning-efforts = [\"low\", \"medium\", \"high\", \"xhigh\", \"ultra\", \"max\"]",
                "",
                "[mcp_servers.example]",
                "command = \"node\"",
                "args = [\"server.js\"]",
                "",
                "[model_providers.deepseek]",
                "name = \"deepseek\"",
                "base_url = \"https://api.deepseek.com/\"",
                "wire_api = \"responses\"",
                "experimental_bearer_token = " + JsonConvert.SerializeObject(Secret),
                "supports_standalone_web_search = true",
                "",
                "# trailing comment",
                "[features]",
                "standalone_web_search = true",
                "",
            });
            var configText = string.Join("\n", lines);
            if (emptyActive)
            {
                var emptyLines = new List<string>
                {
                    "# no model selected yet",
                    "model_provider = \"deepseek\"",
                };
                if (!configWithoutCatalogKey) emptyLines.Add("model_catalog_json = " + JsonConvert.SerializeObject(catalogPath));
                emptyLines.AddRange(new[]
                {
                    "",
                    "[model_providers.deepseek]",
                    "name = \"deepseek\"",
                    "base_url = \"https://api.deepseek.com/\"",
                    "wire_api = \"responses\"",
                    "experimental_bearer_token = " + JsonConvert.SerializeObject(Secret),
                    "",
                });
                configText = string.Join("\n", emptyLines);
            }
            File.WriteAllText(configPath, configText, new UTF8Encoding(false));
            return new Fixture
            {
                Root = root,
                Store = new CodexStore(root),
                ConfigPath = configPath,
                CatalogPath = catalogPath,
                ConfigText = configText,
                CatalogText = catalogText,
            };
        }

        private static SaveModelInput BaseInput()
        {
            return new SaveModelInput
            {
                OriginalSlug = "deepseek-flash",
                Slug = "deepseek-flash",
                DisplayName = "DeepSeek-Flash",
                Reasoning = true,
                Efforts = new List<string> { "low", "high", "max" },
                DefaultEffort = "high",
                ContextWindow = 1048576,
                ImageInput = true,
                Provider = new ProviderInput
                {
                    Id = "deepseek",
                    IsNew = false,
                    Name = "deepseek",
                    BaseUrl = "https://api.deepseek.com/",
                    AuthMode = "apiKey",
                    EnvKey = "",
                    ApiKey = "",
                    ClearToken = false,
                },
                Activate = false,
            };
        }

        private static TomlTable ReadConfig(Fixture fixture)
        {
            var document = Toml.Parse(File.ReadAllText(fixture.ConfigPath, Encoding.UTF8));
            if (document.HasErrors) throw new Exception("config did not parse: " + document.Diagnostics[0]);
            return document.ToModel();
        }

        private static TomlTable ReadProvider(TomlTable config, string id)
        {
            var providers = (TomlTable)config["model_providers"];
            return (TomlTable)providers[id];
        }

        private static object Get(TomlTable table, string key)
        {
            object value;
            return table != null && table.TryGetValue(key, out value) ? value : null;
        }

        private static ModelInfo Model(ManagerState state, string slug)
        {
            return state.Models.FirstOrDefault(model => model.Slug == slug);
        }

        private static JObject ReadCatalogObject(Fixture fixture)
        {
            return JObject.Parse(File.ReadAllText(fixture.CatalogPath, Encoding.UTF8));
        }

        private static JObject CatalogEntry(Fixture fixture, string slug)
        {
            return (JObject)((JArray)ReadCatalogObject(fixture)["models"]).First(token => token["slug"].Value<string>() == slug);
        }

        private static JObject ReadMapping(Fixture fixture)
        {
            return JObject.Parse(File.ReadAllText(Path.Combine(fixture.Root, ".codex-model-manager.json"), Encoding.UTF8));
        }

        private static void LoadsState()
        {
            var fixture = CreateFixture();
            try
            {
                var state = fixture.Store.LoadState();
                AssertEqual(2, state.Models.Count);
                var flash = Model(state, "deepseek-flash");
                var pro = Model(state, "deepseek-v4-pro");
                AssertTrue(flash != null && pro != null, "both seed models should load");
                AssertEqual("max", flash.DefaultEffort);
                AssertEqual("deepseek", flash.ProviderId);
                AssertEqual("deepseek", pro.ProviderId);
                AssertEqual("high", pro.DefaultEffort);
                AssertFalse(pro.ImageInput, "pro is text only");
                AssertEqual("deepseek-flash", state.ActiveModel);
                AssertEqual("deepseek", state.ActiveProvider);
                AssertEqual("max", state.ActiveEffort);
                AssertTrue(state.CatalogConfigured, "catalog is configured");
                AssertEqual("low|medium|high|xhigh|max|ultra", string.Join("|", state.EffortChoices));
                var deepseek = state.Providers.First(provider => provider.Id == "deepseek");
                AssertTrue(deepseek.HasToken, "token present");
                AssertEqual("••••••••5678", deepseek.TokenMasked);
                AssertTrue(state.Providers.Any(provider => provider.Id == "openai" && provider.Builtin), "OpenAI is listed as builtin");
                var serialized = JsonConvert.SerializeObject(state, JsonDefaults.ApiSettings);
                AssertFalse(serialized.Contains(Secret), "state must not expose the raw token");
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void SaveActive()
        {
            var fixture = CreateFixture();
            try
            {
                var catalogBefore = ReadCatalogObject(fixture);
                var otherBefore = ((JArray)catalogBefore["models"])[1];
                var input = BaseInput();
                input.DisplayName = "DeepSeek Flash Updated";
                input.Efforts = new List<string> { "low", "max" };
                input.DefaultEffort = "max";
                input.ContextWindow = 200000;
                input.ImageInput = false;
                var state = fixture.Store.SaveModel(input);

                AssertEqual("deepseek-flash", state.ActiveModel);
                AssertEqual("max", state.ActiveEffort);
                AssertEqual(200000L, Model(state, "deepseek-flash").ContextWindow);
                AssertFalse(JsonConvert.SerializeObject(state, JsonDefaults.ApiSettings).Contains(Secret), "state masks token");

                var text = File.ReadAllText(fixture.ConfigPath, Encoding.UTF8);
                var config = ReadConfig(fixture);
                AssertEqual("deepseek-flash", Get(config, "model"));
                AssertEqual("deepseek", Get(config, "model_provider"));
                AssertEqual(200000L, Get(config, "model_context_window"));
                AssertEqual("max", Get(config, "model_reasoning_effort"));
                AssertEqual(Path.GetFullPath(fixture.CatalogPath), Get(config, "model_catalog_json"));
                AssertEqual(true, Get(config, "show_raw_agent_reasoning"));
                AssertEqual(1, ((TomlArray)Get(config, "notify")).Count);
                AssertEqual("node", Get((TomlTable)Get((TomlTable)Get(config, "mcp_servers"), "example"), "command"));
                AssertTrue(Get((TomlTable)Get(config, "desktop"), "enabled-reasoning-efforts") is TomlArray, "desktop efforts kept");
                AssertEqual(true, Get((TomlTable)Get(config, "features"), "standalone_web_search"));
                var provider = ReadProvider(config, "deepseek");
                AssertEqual(Secret, Get(provider, "experimental_bearer_token"));
                AssertEqual(true, Get(provider, "supports_standalone_web_search"));
                AssertEqual("responses", Get(provider, "wire_api"));
                AssertEqual("https://api.deepseek.com/", Get(provider, "base_url"));
                AssertContains(text, "# Codex configuration");
                AssertContains(text, "# trailing comment");
                AssertContains(text, "notify = [");

                var flash = CatalogEntry(fixture, "deepseek-flash");
                AssertEqual("DeepSeek Flash Updated", flash["display_name"].Value<string>());
                AssertEqual(200000L, flash["context_window"].Value<long>());
                AssertEqual(200000L, flash["max_context_window"].Value<long>());
                AssertEqual("keep this instruction text", flash["base_instructions"].Value<string>());
                AssertEqual("keep this template", flash["model_messages"]["instructions_template"].Value<string>());
                AssertEqual("text", string.Join(",", flash["input_modalities"].Values<string>()));
                AssertEqual(false, flash["supports_image_detail_original"].Value<bool>());
                AssertEqual("max", flash["default_reasoning_level"].Value<string>());
                var levels = (JArray)flash["supported_reasoning_levels"];
                AssertEqual(2, levels.Count);
                AssertEqual("low", levels[0]["effort"].Value<string>());
                AssertEqual("LOW_DESCRIPTION", levels[0]["description"].Value<string>());
                AssertEqual("max", levels[1]["effort"].Value<string>());
                AssertEqual("MAX_DESCRIPTION", levels[1]["description"].Value<string>());
                AssertEqual(1L, flash["priority"].Value<long>());
                AssertEqual("shell_command", flash["shell_type"].Value<string>());
                AssertTrue(JToken.DeepEquals(otherBefore, ((JArray)ReadCatalogObject(fixture)["models"])[1]), "second model untouched");
                AssertTrue(File.ReadAllText(fixture.CatalogPath, Encoding.UTF8).EndsWith("\n"), "catalog trailing newline kept");
                AssertTrue(File.Exists(Path.Combine(fixture.Root, "model-manager-backup", "config.toml.bak")), "config backup exists");
                AssertTrue(File.Exists(Path.Combine(fixture.Root, "model-manager-backup", "models.json.bak")), "catalog backup exists");
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void InactiveThenActivate()
        {
            var fixture = CreateFixture();
            try
            {
                var input = BaseInput();
                input.OriginalSlug = "deepseek-v4-pro";
                input.Slug = "deepseek-v4-pro";
                input.DisplayName = "DeepSeek-V4-Pro";
                input.Reasoning = false;
                input.Efforts = new List<string>();
                input.DefaultEffort = "";
                input.ContextWindow = 64000;
                input.ImageInput = true;
                var saved = fixture.Store.SaveModel(input);
                AssertEqual("deepseek-flash", saved.ActiveModel);
                var configBefore = ReadConfig(fixture);
                AssertEqual("deepseek-flash", Get(configBefore, "model"));
                AssertFalse(configBefore.ContainsKey("model_context_window"), "inactive save leaves active context alone");
                var pro = CatalogEntry(fixture, "deepseek-v4-pro");
                AssertEqual(0, ((JArray)pro["supported_reasoning_levels"]).Count);
                AssertFalse(pro.ContainsKey("default_reasoning_level"), "non-reasoning model has no default level");
                AssertEqual("text,image", string.Join(",", pro["input_modalities"].Values<string>()));
                AssertEqual(true, pro["supports_image_detail_original"].Value<bool>());
                AssertEqual(64000L, pro["context_window"].Value<long>());

                var activated = fixture.Store.ActivateModel("deepseek-v4-pro");
                AssertEqual("deepseek-v4-pro", activated.ActiveModel);
                AssertEqual("", activated.ActiveEffort);
                AssertFalse(Model(activated, "deepseek-v4-pro").Reasoning, "model has reasoning off");
                var config = ReadConfig(fixture);
                AssertEqual("deepseek-v4-pro", Get(config, "model"));
                AssertEqual("deepseek", Get(config, "model_provider"));
                AssertEqual(64000L, Get(config, "model_context_window"));
                AssertFalse(config.ContainsKey("model_reasoning_effort"), "reasoning effort removed");
                AssertEqual("apikey", Get(config, "preferred_auth_method"));
                AssertEqual("api", Get(config, "forced_login_method"));
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void AddModel()
        {
            var fixture = CreateFixture();
            try
            {
                var input = BaseInput();
                input.OriginalSlug = null;
                input.Slug = "qwen-max";
                input.DisplayName = "Qwen Max";
                input.Efforts = new List<string> { "high", "low", "medium" };
                input.DefaultEffort = "high";
                input.ContextWindow = 262144;
                input.ImageInput = true;
                input.Provider = new ProviderInput
                {
                    Id = "",
                    IsNew = true,
                    Name = "Qwen Local",
                    BaseUrl = "https://dashscope.example/v1",
                    AuthMode = "apiKey",
                    ApiKey = "sk-new-key-abc123",
                };
                var saved = fixture.Store.SaveModel(input);
                AssertEqual("deepseek-flash", saved.ActiveModel);
                AssertEqual(3, saved.Models.Count);
                var added = Model(saved, "qwen-max");
                AssertEqual("qwen-local", added.ProviderId);
                AssertEqual("low|medium|high", string.Join("|", added.Efforts));
                AssertEqual("high", added.DefaultEffort);
                AssertEqual(262144L, added.ContextWindow);
                var provider = saved.Providers.First(item => item.Id == "qwen-local");
                AssertEqual("Qwen Local", provider.Name);
                AssertEqual("https://dashscope.example/v1", provider.BaseUrl);
                AssertTrue(provider.HasToken, "new provider has token");
                AssertEqual("••••••••c123", provider.TokenMasked);

                var config = ReadConfig(fixture);
                AssertEqual("deepseek-flash", Get(config, "model"));
                AssertEqual("deepseek", Get(config, "model_provider"));
                var qwen = ReadProvider(config, "qwen-local");
                AssertEqual("Qwen Local", Get(qwen, "name"));
                AssertEqual("https://dashscope.example/v1", Get(qwen, "base_url"));
                AssertEqual("responses", Get(qwen, "wire_api"));
                AssertEqual("sk-new-key-abc123", Get(qwen, "experimental_bearer_token"));

                var entry = CatalogEntry(fixture, "qwen-max");
                AssertEqual("Qwen Max", entry["display_name"].Value<string>());
                AssertEqual("shell_command", entry["shell_type"].Value<string>());
                AssertEqual(true, entry["supported_in_api"].Value<bool>());
                AssertEqual(3L, entry["priority"].Value<long>());
                AssertEqual("high", entry["default_reasoning_level"].Value<string>());
                AssertEqual("low|medium|high", string.Join("|", ((JArray)entry["supported_reasoning_levels"]).Select(level => level["effort"].Value<string>())));
                AssertEqual("text,image", string.Join(",", entry["input_modalities"].Values<string>()));
                AssertEqual(262144L, entry["context_window"].Value<long>());
                AssertEqual("keep this instruction text", entry["base_instructions"].Value<string>());
                AssertEqual("keep this template", entry["model_messages"]["instructions_template"].Value<string>());
                var mapping = ReadMapping(fixture);
                AssertEqual("qwen-local", mapping["providers"]["qwen-max"].Value<string>());
                AssertEqual("deepseek", mapping["providers"]["deepseek-flash"].Value<string>());
                AssertEqual("deepseek", mapping["providers"]["deepseek-v4-pro"].Value<string>());

                var activated = fixture.Store.ActivateModel("qwen-max");
                AssertEqual("qwen-max", activated.ActiveModel);
                AssertEqual("qwen-local", activated.ActiveProvider);
                AssertEqual("deepseek", Model(activated, "deepseek-flash").ProviderId);
                AssertEqual("deepseek", Model(activated, "deepseek-v4-pro").ProviderId);
                var configAfter = ReadConfig(fixture);
                AssertEqual("qwen-max", Get(configAfter, "model"));
                AssertEqual("qwen-local", Get(configAfter, "model_provider"));
                AssertEqual(262144L, Get(configAfter, "model_context_window"));
                AssertEqual("high", Get(configAfter, "model_reasoning_effort"));

                input.OriginalSlug = "qwen-max";
                input.Provider = new ProviderInput
                {
                    Id = "qwen-local",
                    IsNew = false,
                    Name = "Qwen API",
                    BaseUrl = "https://dashscope.example/v1",
                    AuthMode = "apiKey",
                };
                fixture.Store.SaveModel(input);
                var providerAfter = ReadProvider(ReadConfig(fixture), "qwen-local");
                AssertEqual("Qwen API", Get(providerAfter, "name"));
                AssertEqual("sk-new-key-abc123", Get(providerAfter, "experimental_bearer_token"));

                var afterDelete = fixture.Store.DeleteModel("qwen-max");
                AssertEqual("deepseek-v4-pro", afterDelete.ActiveModel);
                AssertEqual("deepseek", afterDelete.ActiveProvider);
                AssertEqual("deepseek", Model(afterDelete, "deepseek-v4-pro").ProviderId);
                AssertEqual("deepseek", Get(ReadConfig(fixture), "model_provider"));
                var mappingAfterDelete = ReadMapping(fixture);
                AssertFalse(mappingAfterDelete["providers"].ToObject<Dictionary<string, string>>().ContainsKey("qwen-max"), "mapping removed");
                AssertEqual("deepseek", mappingAfterDelete["providers"]["deepseek-v4-pro"].Value<string>());
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void Credentials()
        {
            var fixture = CreateFixture();
            try
            {
                var input = BaseInput();
                input.Provider.AuthMode = "env";
                input.Provider.EnvKey = "DEEPSEEK_API_KEY";
                fixture.Store.SaveModel(input);
                var state = fixture.Store.LoadState();
                var deepseek = state.Providers.First(item => item.Id == "deepseek");
                AssertEqual("env", deepseek.AuthMode);
                AssertEqual("DEEPSEEK_API_KEY", deepseek.EnvKey);
                AssertFalse(deepseek.HasToken, "direct token is removed");
                var provider = ReadProvider(ReadConfig(fixture), "deepseek");
                AssertEqual("DEEPSEEK_API_KEY", Get(provider, "env_key"));
                AssertFalse(provider.ContainsKey("experimental_bearer_token"), "token removed with env auth");
                AssertEqual(true, Get(provider, "supports_standalone_web_search"));

                input = BaseInput();
                input.Provider.ApiKey = "sk-replacement-key-9999";
                fixture.Store.SaveModel(input);
                state = fixture.Store.LoadState();
                deepseek = state.Providers.First(item => item.Id == "deepseek");
                AssertEqual("apiKey", deepseek.AuthMode);
                AssertEqual("••••••••9999", deepseek.TokenMasked);
                AssertFalse(JsonConvert.SerializeObject(state, JsonDefaults.ApiSettings).Contains("sk-replacement-key-9999"), "state masks new token");
                provider = ReadProvider(ReadConfig(fixture), "deepseek");
                AssertEqual("sk-replacement-key-9999", Get(provider, "experimental_bearer_token"));
                AssertFalse(provider.ContainsKey("env_key"), "env key removed");

                input = BaseInput();
                input.Provider.ClearToken = true;
                fixture.Store.SaveModel(input);
                provider = ReadProvider(ReadConfig(fixture), "deepseek");
                AssertFalse(provider.ContainsKey("experimental_bearer_token"), "token cleared");
                AssertFalse(provider.ContainsKey("env_key"), "env key cleared");
                AssertFalse(fixture.Store.LoadState().Providers.First(item => item.Id == "deepseek").HasToken, "no token left");
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void Validation()
        {
            var fixture = CreateFixture();
            try
            {
                var configBefore = File.ReadAllText(fixture.ConfigPath, Encoding.UTF8);
                var catalogBefore = File.ReadAllText(fixture.CatalogPath, Encoding.UTF8);
                AssertThrows(() => { var input = BaseInput(); input.Slug = "   "; fixture.Store.SaveModel(input); }, "模型名");
                AssertThrows(() => { var input = BaseInput(); input.OriginalSlug = null; input.Slug = "deepseek-flash"; fixture.Store.SaveModel(input); }, "同名模型");
                AssertThrows(() => { var input = BaseInput(); input.ContextWindow = 0; fixture.Store.SaveModel(input); }, "上下文大小");
                AssertThrows(() => { var input = BaseInput(); input.Efforts = new List<string>(); input.DefaultEffort = ""; fixture.Store.SaveModel(input); }, "至少选择一个");
                AssertThrows(() => { var input = BaseInput(); input.Efforts = new List<string> { "low" }; input.DefaultEffort = "high"; fixture.Store.SaveModel(input); }, "默认推理强度");
                AssertThrows(() => { var input = BaseInput(); input.Provider = new ProviderInput { IsNew = true, Name = "Bad", BaseUrl = "not a url" }; fixture.Store.SaveModel(input); }, "Base URL 格式");
                AssertThrows(() => { var input = BaseInput(); input.Provider = new ProviderInput { IsNew = true, Name = "Bad", BaseUrl = "ftp://example.com/v1" }; fixture.Store.SaveModel(input); }, "http");
                AssertThrows(() => { var input = BaseInput(); input.Provider.AuthMode = "env"; input.Provider.EnvKey = "1BAD"; fixture.Store.SaveModel(input); }, "环境变量名");
                AssertThrows(() => { var input = BaseInput(); input.Provider.ApiKey = "bad key"; fixture.Store.SaveModel(input); }, "API Key");
                AssertEqual(configBefore, File.ReadAllText(fixture.ConfigPath, Encoding.UTF8));
                AssertEqual(catalogBefore, File.ReadAllText(fixture.CatalogPath, Encoding.UTF8));
                AssertEqual(2, fixture.Store.LoadState().Models.Count);
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void Delete()
        {
            var fixture = CreateFixture();
            try
            {
                var state = fixture.Store.DeleteModel("deepseek-flash");
                AssertEqual(1, state.Models.Count);
                AssertEqual("deepseek-v4-pro", state.ActiveModel);
                AssertEqual("deepseek", state.ActiveProvider);
                AssertEqual("high", state.ActiveEffort);
                var config = ReadConfig(fixture);
                AssertEqual("deepseek-v4-pro", Get(config, "model"));
                AssertEqual("deepseek", Get(config, "model_provider"));
                AssertEqual("high", Get(config, "model_reasoning_effort"));
                AssertEqual(1048576L, Get(config, "model_context_window"));
                var mapping = ReadMapping(fixture);
                AssertFalse(mapping["providers"].ToObject<Dictionary<string, string>>().ContainsKey("deepseek-flash"), "deleted model mapping removed");
                AssertEqual("deepseek", mapping["providers"]["deepseek-v4-pro"].Value<string>());
                var catalogBefore = File.ReadAllText(fixture.CatalogPath, Encoding.UTF8);
                var configBefore = File.ReadAllText(fixture.ConfigPath, Encoding.UTF8);
                AssertThrows(() => fixture.Store.DeleteModel("deepseek-v4-pro"), "至少保留一个模型");
                AssertEqual(catalogBefore, File.ReadAllText(fixture.CatalogPath, Encoding.UTF8));
                AssertEqual(configBefore, File.ReadAllText(fixture.ConfigPath, Encoding.UTF8));
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void MissingCatalogPath()
        {
            var fixture = CreateFixture(emptyActive: true, configWithoutCatalogKey: true);
            try
            {
                var state = fixture.Store.LoadState();
                AssertFalse(state.CatalogConfigured, "catalog key absent");
                AssertEqual("", state.ActiveModel);
                AssertEqual(2, state.Models.Count);
                AssertFalse(ReadConfig(fixture).ContainsKey("model"), "no active model yet");

                var input = BaseInput();
                input.OriginalSlug = null;
                input.Slug = "first-model";
                input.DisplayName = "First Model";
                input.Reasoning = false;
                input.Efforts = new List<string>();
                input.DefaultEffort = "";
                input.ContextWindow = 32768;
                input.ImageInput = false;
                input.Provider = new ProviderInput
                {
                    Id = "",
                    IsNew = true,
                    Name = "First Provider",
                    BaseUrl = "http://127.0.0.1:1234/v1",
                    AuthMode = "env",
                    EnvKey = "FIRST_PROVIDER_KEY",
                };
                state = fixture.Store.SaveModel(input);
                AssertEqual("first-model", state.ActiveModel);
                AssertEqual(3, state.Models.Count);
                AssertTrue(state.CatalogConfigured, "catalog key added");
                AssertEqual(Path.GetFullPath(fixture.CatalogPath), state.CatalogPath);
                var config = ReadConfig(fixture);
                AssertEqual("first-model", Get(config, "model"));
                AssertEqual("first-provider", Get(config, "model_provider"));
                AssertEqual(Path.GetFullPath(fixture.CatalogPath).Replace('\\', '/'), Get(config, "model_catalog_json"));
                AssertEqual(32768L, Get(config, "model_context_window"));
                AssertEqual("apikey", Get(config, "preferred_auth_method"));
                AssertEqual("api", Get(config, "forced_login_method"));
                var provider = ReadProvider(config, "first-provider");
                AssertEqual("FIRST_PROVIDER_KEY", Get(provider, "env_key"));
                AssertEqual("http://127.0.0.1:1234/v1", Get(provider, "base_url"));
                var entry = CatalogEntry(fixture, "first-model");
                AssertEqual(0, ((JArray)entry["supported_reasoning_levels"]).Count);
                AssertFalse(entry.ContainsKey("default_reasoning_level"), "no default level for non-reasoning");
                AssertEqual("shell_command", entry["shell_type"].Value<string>());
                AssertEqual("list", entry["visibility"].Value<string>());
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void Rename()
        {
            var fixture = CreateFixture();
            try
            {
                var input = BaseInput();
                input.OriginalSlug = null;
                input.Slug = "qwen-max";
                input.DisplayName = "Qwen Max";
                input.Efforts = new List<string> { "high", "low" };
                input.DefaultEffort = "high";
                input.ContextWindow = 131072;
                input.ImageInput = false;
                input.Provider = new ProviderInput
                {
                    Id = "",
                    IsNew = true,
                    Name = "Qwen",
                    BaseUrl = "https://qwen.example/v1",
                    AuthMode = "apiKey",
                    ApiKey = "sk-qwen-key-0001",
                };
                fixture.Store.SaveModel(input);
                input.OriginalSlug = "qwen-max";
                input.Slug = "qwen-max-2";
                input.DisplayName = "Qwen Max 2";
                input.Provider = new ProviderInput
                {
                    Id = "qwen",
                    IsNew = false,
                    Name = "Qwen",
                    BaseUrl = "https://qwen.example/v1",
                    AuthMode = "apiKey",
                };
                var state = fixture.Store.SaveModel(input);
                AssertFalse(state.Models.Any(model => model.Slug == "qwen-max"), "old slug removed");
                AssertEqual("qwen", Model(state, "qwen-max-2").ProviderId);
                var mapping = ReadMapping(fixture);
                var providers = mapping["providers"].ToObject<Dictionary<string, string>>();
                AssertFalse(providers.ContainsKey("qwen-max"), "old mapping removed");
                AssertEqual("qwen", providers["qwen-max-2"]);
                AssertEqual("sk-qwen-key-0001", Get(ReadProvider(ReadConfig(fixture), "qwen"), "experimental_bearer_token"));
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void EmptyCatalog()
        {
            var fixture = CreateFixture();
            try
            {
                File.WriteAllText(fixture.CatalogPath, "{\n  \"models\": []\n}\n", new UTF8Encoding(false));
                var before = fixture.Store.LoadState();
                AssertEqual(0, before.Models.Count);
                var input = BaseInput();
                input.OriginalSlug = null;
                input.Slug = "solo-model";
                input.DisplayName = "Solo Model";
                input.Reasoning = false;
                input.Efforts = new List<string>();
                input.DefaultEffort = "";
                input.ContextWindow = 32768;
                input.ImageInput = false;
                input.Provider = new ProviderInput
                {
                    Id = "",
                    IsNew = true,
                    Name = "Solo Provider",
                    BaseUrl = "http://127.0.0.1:8080/v1",
                    AuthMode = "apiKey",
                    ApiKey = "sk-solo-key-0001",
                };
                var state = fixture.Store.SaveModel(input);
                AssertEqual(1, state.Models.Count);
                var entry = CatalogEntry(fixture, "solo-model");
                var instructions = entry["base_instructions"].Value<string>();
                AssertTrue(instructions != null && instructions.Length > 40, "fallback instructions present");
                AssertFalse(entry.ContainsKey("model_messages"), "no vendor messages copied in empty catalog");
                AssertEqual("shell_command", entry["shell_type"].Value<string>());
                AssertEqual(false, entry["supports_reasoning_summaries"].Value<bool>());
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void ProviderDriftRepair()
        {
            var fixture = CreateFixture();
            try
            {
                var input = BaseInput();
                input.OriginalSlug = null;
                input.Slug = "qwen3.8-flash";
                input.DisplayName = "Qwen 3.8 Flash";
                input.Reasoning = false;
                input.Efforts = new List<string>();
                input.DefaultEffort = "";
                input.ContextWindow = 262144;
                input.ImageInput = false;
                input.Provider = new ProviderInput
                {
                    Id = "",
                    IsNew = true,
                    Name = "Qoder",
                    BaseUrl = "http://127.0.0.1:8781/v1",
                    AuthMode = "apiKey",
                    ApiKey = "sk-qoder-test-0001",
                };
                input.Activate = true;
                var added = fixture.Store.SaveModel(input);
                var qoderId = Model(added, "qwen3.8-flash").ProviderId;
                AssertTrue(qoderId != "deepseek", "the new model lives on its own provider");
                AssertEqual(qoderId, added.ActiveProvider);
                AssertEqual(qoderId, added.ActiveModelProvider);

                var driftedText = TomlPatch.PatchTopLevel(
                    File.ReadAllText(fixture.ConfigPath, Encoding.UTF8),
                    new Dictionary<string, object> { { "model_provider", "deepseek" } },
                    new List<string>());
                File.WriteAllText(fixture.ConfigPath, driftedText, new UTF8Encoding(false));

                var drifted = fixture.Store.LoadState();
                AssertEqual("qwen3.8-flash", drifted.ActiveModel);
                AssertEqual("deepseek", drifted.ActiveProvider);
                AssertEqual(qoderId, drifted.ActiveModelProvider);

                var repaired = fixture.Store.RepairActiveProvider();
                AssertEqual(qoderId, repaired.ActiveProvider);
                AssertEqual(qoderId, repaired.ActiveModelProvider);
                var config = ReadConfig(fixture);
                AssertEqual(qoderId, Get(config, "model_provider"));
                AssertEqual("qwen3.8-flash", Get(config, "model"));
                AssertEqual(262144L, Get(config, "model_context_window"));

                var again = fixture.Store.RepairActiveProvider();
                AssertEqual(qoderId, again.ActiveProvider);
                AssertEqual(qoderId, Get(ReadConfig(fixture), "model_provider"));
            }
            finally
            {
                fixture.Dispose();
            }
        }

        private static void GatewayToggle()
        {
            var fixture = CreateFixture();
            var port = 18913;
            var timeoutSeconds = 240;
            try
            {
                AssertThrows(() => fixture.Store.ApplyGateway(true, port, false, 5), "超时时间");
                var enabled = fixture.Store.ApplyGateway(true, port, false, timeoutSeconds);
                AssertTrue(enabled.Enabled, "gateway should be enabled");
                AssertEqual(port, enabled.Port);
                AssertEqual(timeoutSeconds, enabled.TimeoutSeconds);
                var config = ReadConfig(fixture);
                AssertEqual("codex_gateway", Get(config, "model_provider"));
                var gatewayTable = ReadProvider(config, "codex_gateway");
                AssertEqual("OpenAI", Get(gatewayTable, "name"));
                AssertEqual("http://127.0.0.1:" + port + "/v1", Get(gatewayTable, "base_url"));
                AssertEqual("responses", Get(gatewayTable, "wire_api"));

                // Older builds labelled the provider "Codex 网关"; starting up should migrate that label.
                var oldConfig = File.ReadAllText(fixture.ConfigPath, Encoding.UTF8)
                    .Replace("name = \"OpenAI\"", "name = \"Codex 网关\"");
                File.WriteAllText(fixture.ConfigPath, oldConfig, new UTF8Encoding(false));
                AssertEqual("Codex 网关", Get(ReadProvider(ReadConfig(fixture), "codex_gateway"), "name"));
                AssertTrue(fixture.Store.StartGatewayFromSettings(), "saved gateway settings should start");
                AssertEqual("OpenAI", Get(ReadProvider(ReadConfig(fixture), "codex_gateway"), "name"));

                var mapping = ReadMapping(fixture);
                AssertEqual(true, mapping["gateway"]["enabled"].Value<bool>());
                AssertEqual(port, mapping["gateway"]["port"].Value<int>());
                AssertEqual(timeoutSeconds, mapping["gateway"]["timeoutSeconds"].Value<int>());
                AssertEqual("deepseek", mapping["providers"]["deepseek-flash"].Value<string>());

                var state = fixture.Store.LoadState();
                AssertTrue(state.Gateway.Enabled, "state reflects the enabled gateway");
                AssertEqual(timeoutSeconds, state.Gateway.TimeoutSeconds);
                AssertEqual("codex_gateway", state.ActiveModelProvider);

                var target = fixture.Store.ResolveGatewayTarget("deepseek-flash");
                AssertTrue(target != null, "mapped model resolves to its provider");
                AssertEqual("deepseek", target.ProviderId);
                AssertEqual("https://api.deepseek.com/", target.BaseUrl);
                AssertEqual(Secret, target.Token);
                AssertEqual(null, fixture.Store.ResolveGatewayTarget("no-such-model"));

                var models = fixture.Store.ListGatewayModels();
                AssertEqual(2, models.Count);

                var disabled = fixture.Store.ApplyGateway(false, port, false, timeoutSeconds);
                AssertFalse(disabled.Enabled, "gateway should be disabled");
                AssertFalse(disabled.Running, "gateway should stop listening");
                AssertEqual("deepseek", Get(ReadConfig(fixture), "model_provider"));
            }
            finally
            {
                fixture.Store.ApplyGateway(false, port, false, timeoutSeconds);
                fixture.Dispose();
            }
        }

        private static int FreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static void GatewayHeaderForwarding()
        {
            var upstreamPort = FreePort();
            var gatewayPort = FreePort();
            var received = new ManualResetEventSlim(false);
            var captured = "";
            var upstream = new TcpListener(IPAddress.Loopback, upstreamPort);
            upstream.Start();
            var upstreamThread = new Thread(() =>
            {
                try
                {
                    using (var client = upstream.AcceptTcpClient())
                    using (var stream = client.GetStream())
                    {
                        var buffer = new byte[8192];
                        var builder = new StringBuilder();
                        while (builder.ToString().IndexOf("\r\n\r\n", StringComparison.Ordinal) < 0)
                        {
                            var read = stream.Read(buffer, 0, buffer.Length);
                            if (read <= 0) break;
                            builder.Append(Encoding.ASCII.GetString(buffer, 0, read));
                        }
                        captured = builder.ToString();
                        var body = Encoding.UTF8.GetBytes("event: response.completed\ndata: {}\n\n");
                        var head = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nContent-Length: " +
                            body.Length + "\r\nConnection: close\r\n\r\n");
                        stream.Write(head, 0, head.Length);
                        stream.Write(body, 0, body.Length);
                        stream.Flush();
                    }
                }
                catch
                {
                    // The assertions below report anything missing from the forwarded request.
                }
                finally
                {
                    received.Set();
                }
            }) { IsBackground = true };
            upstreamThread.Start();

            var gateway = new GatewayServer(
                model => new GatewayTarget
                {
                    ProviderId = "test",
                    BaseUrl = "http://127.0.0.1:" + upstreamPort + "/v1",
                    Token = "upstream-secret",
                },
                () => new List<GatewayModelInfo>(),
                null);
            try
            {
                AssertTrue(gateway.Start(gatewayPort), "gateway should start");
                using (var client = new TcpClient("127.0.0.1", gatewayPort))
                using (var stream = client.GetStream())
                {
                    var body = Encoding.UTF8.GetBytes("{\"model\":\"demo\"}");
                    var request = Encoding.ASCII.GetBytes(
                        "POST /v1/responses HTTP/1.1\r\n" +
                        "Host: 127.0.0.1:" + gatewayPort + "\r\n" +
                        "User-Agent: codex_cli_rs/0.178.0\r\n" +
                        "originator: codex_cli_rs\r\n" +
                        "session_id: session-123\r\n" +
                        "OpenAI-Beta: responses=experimental\r\n" +
                        "Authorization: Bearer client-dummy\r\n" +
                        "Content-Type: application/json\r\n" +
                        "Content-Length: " + body.Length + "\r\n\r\n");
                    stream.Write(request, 0, request.Length);
                    stream.Write(body, 0, body.Length);
                    stream.Flush();
                    stream.ReadTimeout = 10000;
                    var buffer = new byte[4096];
                    while (true)
                    {
                        var read = stream.Read(buffer, 0, buffer.Length);
                        if (read <= 0) break;
                    }
                }
                AssertTrue(received.Wait(TimeSpan.FromSeconds(5)), "upstream should receive the forwarded request");
                var lower = captured.ToLowerInvariant();
                AssertContains(lower, "user-agent: codex_cli_rs/0.178.0");
                AssertContains(lower, "originator: codex_cli_rs");
                AssertContains(lower, "session_id: session-123");
                AssertContains(lower, "openai-beta: responses=experimental");
                AssertContains(lower, "authorization: bearer upstream-secret");
                AssertFalse(lower.Contains("codexmodelmanager-gateway"), "the gateway must not expose its own agent name");
                AssertFalse(lower.Contains("client-dummy"), "the client's own authorization header must not be forwarded");
            }
            finally
            {
                gateway.Dispose();
                upstream.Stop();
            }
        }

        private static void TomlPatchTests()
        {
            var source = string.Join("\r\n", new[]
            {
                "# Codex settings",
                "notify = [",
                "  \"first-item\",",
                "  \"second-item\",",
                "]",
                "",
                "model = \"old\"",
                "model_reasoning_effort = \"low\"",
                "",
                "[model_providers.deepseek]",
                "name = \"deepseek\"",
                "base_url = \"https://api.deepseek.com/\"",
                "wire_api = \"responses\"",
                "",
            });
            var patched = TomlPatch.PatchTopLevel(
                source,
                new Dictionary<string, object> { { "model", "new" }, { "model_context_window", 131072 } },
                new[] { "model_reasoning_effort" });
            AssertContains(patched, "# Codex settings");
            AssertContains(patched, "\r\n");
            var doc = Toml.Parse(patched);
            AssertFalse(doc.HasErrors, "patched top-level config parses");
            var model = doc.ToModel();
            AssertEqual("new", Get(model, "model"));
            AssertEqual(131072L, Get(model, "model_context_window"));
            AssertFalse(model.ContainsKey("model_reasoning_effort"), "removed key");
            AssertEqual(2, ((TomlArray)Get(model, "notify")).Count);

            var quoted = string.Join("\n", new[]
            {
                "model = \"m\"",
                "",
                "[model_providers.\"my.provider\"]",
                "name = \"Old\"",
                "base_url = \"https://old.example/v1\"",
                "env_key = \"OLD_KEY\"",
                "wire_api = \"responses\"",
                "",
                "[model_providers.\"my.provider\".http_headers]",
                "X-Trace = \"keep\"",
                "",
                "[features]",
                "flag = true",
            });
            var tablePatched = TomlPatch.PatchTable(
                quoted,
                new List<string> { "model_providers", "my.provider" },
                new Dictionary<string, object>
                {
                    { "name", "New" },
                    { "base_url", "https://new.example/v1" },
                    { "env_key", "NEW_KEY" },
                });
            var tableDoc = Toml.Parse(tablePatched);
            AssertFalse(tableDoc.HasErrors, "patched provider table parses");
            var parsed = tableDoc.ToModel();
            var provider = (TomlTable)((TomlTable)parsed["model_providers"])["my.provider"];
            AssertEqual("New", Get(provider, "name"));
            AssertEqual("NEW_KEY", Get(provider, "env_key"));
            AssertEqual("keep", Get((TomlTable)provider["http_headers"], "X-Trace"));
            AssertEqual(true, Get((TomlTable)parsed["features"], "flag"));

            var appended = TomlPatch.PatchTable(
                "",
                new List<string> { "model_providers", "local" },
                new Dictionary<string, object>
                {
                    { "name", "Local" },
                    { "base_url", "http://127.0.0.1:8080/v1" },
                    { "wire_api", "responses" },
                });
            var appendedDoc = Toml.Parse(appended);
            AssertFalse(appendedDoc.HasErrors, "new table parses");
            AssertTrue(appended.StartsWith("["), "starts with table");
        }
    }
}
