using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TiaAssistant.Common.Json;

namespace TiaAssistant.Server.Mcp
{
    /// <summary>Definizione di un tool MCP: nome, descrizione, schema degli argomenti e funzione che lo esegue.</summary>
    public sealed class Tool
    {
        public string Name;
        public string Description;
        public JObject InputSchema;
        public bool ReadOnly;
        public bool Destructive;
        public Func<Args, object> Handler;

        public JObject ToJson()
        {
            return new JObject
            {
                ["name"] = Name,
                ["description"] = Description,
                ["inputSchema"] = InputSchema,
                ["annotations"] = new JObject
                {
                    ["readOnlyHint"] = ReadOnly,
                    ["destructiveHint"] = Destructive,
                    ["openWorldHint"] = false
                }
            };
        }
    }

    public sealed class ToolRegistry
    {
        private readonly Dictionary<string, Tool> tools = new Dictionary<string, Tool>(StringComparer.OrdinalIgnoreCase);

        public IEnumerable<Tool> All => tools.Values;

        public ToolRegistry Add(string name, string description, Schema schema, Func<Args, object> handler, bool readOnly = false, bool destructive = false)
        {
            tools[name] = new Tool { Name = name, Description = description, InputSchema = schema.Build(), Handler = handler, ReadOnly = readOnly, Destructive = destructive };
            return this;
        }

        public Tool Find(string name)
        {
            return tools.TryGetValue(name ?? "", out Tool t) ? t : null;
        }

        public JArray ToJson()
        {
            return new JArray(tools.Values.Select(t => t.ToJson()));
        }
    }

    /// <summary>Costruttore compatto di JSON Schema per gli argomenti dei tool.</summary>
    public sealed class Schema
    {
        private readonly JObject properties = new JObject();
        private readonly JArray required = new JArray();

        public static Schema Empty => new Schema();

        public Schema Str(string name, string description, bool req = false, params string[] allowed)
        {
            JObject p = new JObject { ["type"] = "string", ["description"] = description };
            if (allowed != null && allowed.Length > 0)
                p["enum"] = new JArray(allowed);
            return Prop(name, p, req);
        }

        public Schema Int(string name, string description, bool req = false)
        {
            return Prop(name, new JObject { ["type"] = "integer", ["description"] = description }, req);
        }

        public Schema Bool(string name, string description, bool defaultValue)
        {
            return Prop(name, new JObject { ["type"] = "boolean", ["description"] = description, ["default"] = defaultValue }, false);
        }

        public Schema List(string name, string description, bool req = false)
        {
            return Prop(name, new JObject { ["type"] = "array", ["items"] = new JObject { ["type"] = "string" }, ["description"] = description }, req);
        }

        private Schema Prop(string name, JObject p, bool req)
        {
            properties[name] = p;
            if (req)
                required.Add(name);
            return this;
        }

        public JObject Build()
        {
            JObject o = new JObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false };
            if (required.Count > 0)
                o["required"] = required;
            return o;
        }
    }
}
