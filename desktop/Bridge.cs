using System;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using CodexModelManager.Backend;

namespace CodexModelManager
{
    internal sealed class Bridge
    {
        private readonly CodexStore _store;
        private readonly JsonSerializer _serializer;

        public Bridge(CodexStore store)
        {
            _store = store;
            _serializer = JsonSerializer.Create(JsonDefaults.ApiSettings);
        }

        public string HandleMessage(string messageJson)
        {
            JToken id = JValue.CreateNull();
            try
            {
                var request = JObject.Parse(messageJson);
                id = request["id"] ?? JValue.CreateNull();
                var method = request["method"]?.Value<string>() ?? "";
                var parameters = request["params"];
                var value = Handle(method, parameters);
                var response = new JObject
                {
                    ["id"] = id,
                    ["result"] = new JObject
                    {
                        ["ok"] = true,
                        ["value"] = value ?? JValue.CreateNull(),
                    },
                };
                return response.ToString(Formatting.None);
            }
            catch (ManagerException exception)
            {
                return ErrorResponse(id, exception.Message);
            }
            catch (Exception exception)
            {
                return ErrorResponse(id, "操作失败：" + exception.Message);
            }
        }

        private JToken Handle(string method, JToken parameters)
        {
            switch (method)
            {
                case "getState":
                    return JToken.FromObject(_store.LoadState(), _serializer);
                case "saveModel":
                    var input = parameters == null ? new SaveModelInput() : parameters.ToObject<SaveModelInput>(_serializer);
                    return JToken.FromObject(_store.SaveModel(input), _serializer);
                case "activateModel":
                    return JToken.FromObject(_store.ActivateModel(Argument(parameters, "slug")), _serializer);
                case "repairActiveProvider":
                    return JToken.FromObject(_store.RepairActiveProvider(), _serializer);
                case "applyGateway":
                    return JToken.FromObject(ApplyGateway(parameters), _serializer);
                case "deleteModel":
                    return JToken.FromObject(_store.DeleteModel(Argument(parameters, "slug")), _serializer);
                case "openConfig":
                    OpenConfig();
                    return JValue.CreateNull();
                case "openConfigFolder":
                    OpenConfigFolder();
                    return JValue.CreateNull();
                default:
                    throw new ManagerException("未知操作");
            }
        }

        private ManagerState ApplyGateway(JToken parameters)
        {
            if (parameters == null) throw new ManagerException("缺少网关参数");
            var enabled = parameters["enabled"] != null && parameters["enabled"].Value<bool>();
            var autoStart = parameters["autoStart"] != null && parameters["autoStart"].Value<bool>();
            var port = 8790;
            var portToken = parameters["port"];
            if (portToken != null)
            {
                int parsed;
                if (int.TryParse(portToken.ToString(), out parsed)) port = parsed;
            }
            var timeoutSeconds = GatewaySettings.DefaultTimeoutSeconds;
            var timeoutToken = parameters["timeoutSeconds"];
            if (timeoutToken != null)
            {
                int parsed;
                if (!int.TryParse(timeoutToken.ToString(), out parsed))
                {
                    throw new ManagerException("超时时间需要在 " + GatewaySettings.MinTimeoutSeconds + " 到 " + GatewaySettings.MaxTimeoutSeconds + " 秒之间");
                }
                timeoutSeconds = parsed;
            }
            _store.ApplyGateway(enabled, port, autoStart, timeoutSeconds);
            return _store.LoadState();
        }

        private static string Argument(JToken parameters, string key)
        {
            if (parameters == null) return "";
            if (parameters.Type == JTokenType.String) return parameters.Value<string>() ?? "";
            var value = parameters[key];
            return value == null ? "" : value.Value<string>() ?? "";
        }

        private void OpenConfig()
        {
            if (!File.Exists(_store.ConfigPath)) throw new ManagerException("config.toml 还不存在");
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _store.ConfigPath,
                    UseShellExecute = true,
                });
            }
            catch (Exception exception)
            {
                throw new ManagerException("无法打开 config.toml：" + exception.Message);
            }
        }

        private void OpenConfigFolder()
        {
            if (!Directory.Exists(_store.CodexHome)) throw new ManagerException("配置目录还不存在");
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _store.CodexHome,
                    UseShellExecute = true,
                });
            }
            catch (Exception exception)
            {
                throw new ManagerException("无法打开配置目录：" + exception.Message);
            }
        }

        private static string ErrorResponse(JToken id, string message)
        {
            var response = new JObject
            {
                ["id"] = id ?? JValue.CreateNull(),
                ["result"] = new JObject
                {
                    ["ok"] = false,
                    ["error"] = message,
                },
            };
            return response.ToString(Formatting.None);
        }
    }
}
