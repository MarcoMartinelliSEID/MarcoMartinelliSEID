using System;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.SW;
using TiaAssistant.Common.Config;
using TiaAssistant.Openness.Model;

namespace TiaAssistant.Openness
{
    /// <summary>
    /// Elenco dei PLC del progetto, individuati per nome (non per indice di stazione/device come nel vecchio bridge).
    /// Cerca in tutti i dispositivi, anche dentro le cartelle di dispositivi. L'elenco e' memorizzato e ricostruito
    /// quando cambia il progetto o quando un nome non viene trovato.
    /// </summary>
    public sealed class PlcCatalog
    {
        private sealed class Entry
        {
            public PlcInfo Info;
            public PlcSoftware Software;
        }

        private List<Entry> entries;

        public void Clear()
        {
            entries = null;
        }

        public List<PlcInfo> List(Project project, bool refresh = false)
        {
            if (refresh || entries == null)
                entries = Scan(project);
            return entries.Select(e => e.Info).ToList();
        }

        /// <summary>
        /// PLC indicato per nome del software, del dispositivo o del modulo (senza distinzione maiuscole/minuscole).
        /// Nome vuoto: PLC predefinito della configurazione, altrimenti l'unico PLC del progetto.
        /// </summary>
        public (PlcSoftware Software, PlcInfo Info) Resolve(Project project, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                name = AssistantConfig.Current.DefaultPlc;

            if (entries == null)
                entries = Scan(project);
            Entry found = Find(name);
            if (found == null || !IsValid(found))
            {
                entries = Scan(project);
                found = Find(name);
            }
            if (found != null)
                return (found.Software, found.Info);

            string available = entries.Count == 0 ? "nessun PLC nel progetto" : string.Join(", ", entries.Select(e => e.Info.Name + " (" + e.Info.Device + ")"));
            if (string.IsNullOrWhiteSpace(name))
                throw new InvalidOperationException("Il progetto contiene piu' PLC: indicare \"plc\". Disponibili: " + available);
            throw new InvalidOperationException("PLC \"" + name + "\" non trovato. Disponibili: " + available);
        }

        private Entry Find(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return entries.Count == 1 ? entries[0] : null;
            string n = name.Trim();
            return entries.FirstOrDefault(e => Eq(e.Info.Name, n))
                ?? entries.FirstOrDefault(e => Eq(e.Info.Device, n) || Eq(e.Info.DeviceItem, n) || Eq(e.Info.Device + "/" + e.Info.DeviceItem, n));
        }

        private static bool IsValid(Entry e)
        {
            try
            {
                return e.Software.Name != null;
            }
            catch
            {
                return false;
            }
        }

        private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static List<Entry> Scan(Project project)
        {
            List<Entry> list = new List<Entry>();
            foreach (Device d in project.Devices)
                ScanDevice(d, "", list);
            foreach (DeviceUserGroup g in project.DeviceGroups)
                ScanGroup(g, g.Name, list);
            return list;
        }

        private static void ScanGroup(DeviceUserGroup group, string path, List<Entry> list)
        {
            foreach (Device d in group.Devices)
                ScanDevice(d, path, list);
            foreach (DeviceUserGroup sub in group.Groups)
                ScanGroup(sub, path + "/" + sub.Name, list);
        }

        private static void ScanDevice(Device device, string groupPath, List<Entry> list)
        {
            ScanItems(device, device.DeviceItems, groupPath, list, 0);
        }

        //CPU tipicamente a profondita' 1-2 (rack > CPU); oltre la 4 non si cercano PLC
        private static void ScanItems(Device device, DeviceItemComposition items, string groupPath, List<Entry> list, int depth)
        {
            if (depth > 4)
                return;
            foreach (DeviceItem item in items)
            {
                SoftwareContainer container = item.GetService<SoftwareContainer>();
                if (container?.Software is PlcSoftware sw)
                {
                    string type = null;
                    try { type = item.TypeIdentifier; } catch { }
                    list.Add(new Entry
                    {
                        Software = sw,
                        Info = new PlcInfo { Name = sw.Name, Device = device.Name, DeviceItem = item.Name, DeviceGroup = groupPath, Type = type }
                    });
                    continue;
                }
                ScanItems(device, item.DeviceItems, groupPath, list, depth + 1);
            }
        }
    }
}
