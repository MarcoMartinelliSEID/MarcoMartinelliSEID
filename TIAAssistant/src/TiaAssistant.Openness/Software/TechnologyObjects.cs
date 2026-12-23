using System;
using System.Collections.Generic;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.TechnologicalObjects;

namespace TiaAssistant.Openness.Software
{
    /// <summary>Technology object (es. CONT_C, PID_Compact) nella cartella "Technology objects" del PLC.</summary>
    public static class TechnologyObjects
    {
        public static List<object> List(PlcSoftware sw, string filter, bool withAttributes)
        {
            Func<string, bool> match = ProgramNavigator.NameMatcher(filter);
            List<object> list = new List<object>();
            foreach (TechnologicalInstanceDB to in sw.TechnologicalObjectGroup.TechnologicalObjects)
            {
                if (!match(to.Name))
                    continue;
                list.Add(withAttributes
                    ? (object)new { name = to.Name, number = to.Number, attributes = Attributes(to) }
                    : new { name = to.Name, number = to.Number });
            }
            return list;
        }

        public static TechnologicalInstanceDB Find(PlcSoftware sw, string name)
        {
            return sw.TechnologicalObjectGroup.TechnologicalObjects.Find(name);
        }

        public static TechnologicalInstanceDB Create(PlcSoftware sw, string name, string type, string version)
        {
            return sw.TechnologicalObjectGroup.TechnologicalObjects.Create(name, type, new Version(version));
        }

        /// <summary>Tutti gli attributi leggibili di un oggetto Openness (nome = valore).</summary>
        public static Dictionary<string, string> Attributes(IEngineeringObject obj)
        {
            Dictionary<string, string> values = new Dictionary<string, string>();
            foreach (EngineeringAttributeInfo info in obj.GetAttributeInfos())
            {
                try
                {
                    object v = obj.GetAttribute(info.Name);
                    values[info.Name] = v?.ToString() ?? "";
                }
                catch
                {
                    //attributo non leggibile in questo stato: si ignora
                }
            }
            return values;
        }
    }
}
