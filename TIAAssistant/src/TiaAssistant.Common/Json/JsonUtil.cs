using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using TiaAssistant.Common.IO;

namespace TiaAssistant.Common.Json
{
    /// <summary>Serializzazione JSON uniforme per tutto il progetto (camelCase, null omessi).</summary>
    public static class JsonUtil
    {
        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            NullValueHandling = NullValueHandling.Ignore,
            DateFormatString = "yyyy-MM-ddTHH:mm:ss"
        };

        public static readonly JsonSerializer Serializer = JsonSerializer.Create(Settings);

        public static string Serialize(object value, bool indented = true)
        {
            return JsonConvert.SerializeObject(value, indented ? Formatting.Indented : Formatting.None, Settings);
        }

        public static T Deserialize<T>(string json)
        {
            return JsonConvert.DeserializeObject<T>(json, Settings);
        }

        public static T ReadFile<T>(string path) where T : class
        {
            return File.Exists(path) ? Deserialize<T>(File.ReadAllText(path)) : null;
        }

        public static void WriteFile(string path, object value)
        {
            FileUtil.WriteAtomic(path, Serialize(value));
        }

        public static JToken ToToken(object value)
        {
            return value == null ? JValue.CreateNull() : JToken.FromObject(value, Serializer);
        }
    }

    /// <summary>Lettura tipizzata e validata degli argomenti di un tool (oggetto JSON).</summary>
    public sealed class Args
    {
        private readonly JObject obj;

        public Args(JObject obj)
        {
            this.obj = obj ?? new JObject();
        }

        public JObject Raw => obj;

        public bool Has(string name)
        {
            JToken t = obj[name];
            return t != null && t.Type != JTokenType.Null && !(t.Type == JTokenType.String && string.IsNullOrWhiteSpace((string)t));
        }

        public string Str(string name, string fallback = null)
        {
            return Has(name) ? ((string)obj[name]).Trim() : fallback;
        }

        public string RequiredStr(string name)
        {
            if (!Has(name))
                throw new ArgumentException("Argomento obbligatorio mancante: \"" + name + "\".");
            return Str(name);
        }

        public bool Bool(string name, bool fallback)
        {
            return Has(name) ? obj[name].Value<bool>() : fallback;
        }

        public int? Int(string name)
        {
            return Has(name) ? obj[name].Value<int>() : (int?)null;
        }

        /// <summary>Accetta un array di stringhe oppure una stringa con valori separati da virgola.</summary>
        public List<string> List(string name)
        {
            List<string> list = new List<string>();
            JToken t = obj[name];
            if (t == null || t.Type == JTokenType.Null)
                return list;
            if (t.Type == JTokenType.Array)
            {
                foreach (JToken item in t)
                    AddClean(list, (string)item);
            }
            else
            {
                foreach (string part in ((string)t).Split(','))
                    AddClean(list, part);
            }
            return list;
        }

        public List<string> RequiredList(string name)
        {
            List<string> list = List(name);
            if (list.Count == 0)
                throw new ArgumentException("Argomento obbligatorio mancante o vuoto: \"" + name + "\".");
            return list;
        }

        private static void AddClean(List<string> list, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                list.Add(value.Trim());
        }
    }
}
