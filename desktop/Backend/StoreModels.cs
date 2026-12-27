using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace CodexModelManager.Backend
{
    public sealed class ManagerException : Exception
    {
        public ManagerException(string message) : base(message) { }
    }

    public sealed class ProviderInput
    {
        public string Id { get; set; } = "";
        public bool IsNew { get; set; }
        public string Name { get; set; } = "";
        public string BaseUrl { get; set; } = "";
        public string AuthMode { get; set; } = "apiKey";
        public string EnvKey { get; set; } = "";
        public string ApiKey { get; set; } = "";
        public bool ClearToken { get; set; }
    }

    public sealed class SaveModelInput
    {
        public string OriginalSlug { get; set; }
        public string Slug { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public bool Reasoning { get; set; }
        public List<string> Efforts { get; set; } = new List<string>();
        public string DefaultEffort { get; set; } = "";
        public long ContextWindow { get; set; }
        public bool ImageInput { get; set; }
        public ProviderInput Provider { get; set; } = new ProviderInput();
        public bool Activate { get; set; }
    }

    public sealed class ModelInfo
    {
        public string Slug { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public bool Reasoning { get; set; }
        public List<string> Efforts { get; set; } = new List<string>();
        public string DefaultEffort { get; set; } = "";
        public long ContextWindow { get; set; }
        public bool ImageInput { get; set; }
        public string ProviderId { get; set; } = "";
    }

    public sealed class ProviderInfo
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string BaseUrl { get; set; } = "";
        public string WireApi { get; set; } = "responses";
        public string AuthMode { get; set; } = "apiKey";
        public string EnvKey { get; set; }
        public bool HasToken { get; set; }
        public string TokenMasked { get; set; }
        public bool Builtin { get; set; }
        /// <summary>True for the provider entry that points at the built-in gateway.</summary>
        public bool Gateway { get; set; }
    }

    public sealed class ManagerState
    {
        public string CodexHome { get; set; } = "";
        public string ConfigPath { get; set; } = "";
        public string CatalogPath { get; set; } = "";
        public bool CatalogConfigured { get; set; }
        public bool ConfigExists { get; set; }
        public bool CatalogExists { get; set; }
        public List<ModelInfo> Models { get; set; } = new List<ModelInfo>();
        public List<ProviderInfo> Providers { get; set; } = new List<ProviderInfo>();
        public string ActiveModel { get; set; } = "";
        public string ActiveProvider { get; set; } = "";
        /// <summary>Service the active model is bound to; differs from ActiveProvider when the two drifted apart.</summary>
        public string ActiveModelProvider { get; set; } = "";
        public string ActiveEffort { get; set; } = "";
        public List<string> EffortChoices { get; set; } = new List<string>();
        public GatewayState Gateway { get; set; } = new GatewayState();
    }

    internal sealed class MappingFile
    {
        public int Version { get; set; } = 1;
        public Dictionary<string, string> Providers { get; set; } = new Dictionary<string, string>();
        public GatewaySettings Gateway { get; set; } = new GatewaySettings();
    }

    internal static class JsonDefaults
    {
        public static readonly JsonSerializerSettings ApiSettings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            DateParseHandling = DateParseHandling.None,
            Formatting = Formatting.None,
        };

        public static readonly JsonSerializerSettings FileSettings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            DateParseHandling = DateParseHandling.None,
            Formatting = Formatting.Indented,
        };
    }
}
