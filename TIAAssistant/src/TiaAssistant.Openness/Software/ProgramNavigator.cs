using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using TiaAssistant.Common.IO;
using TiaAssistant.Openness.Model;

namespace TiaAssistant.Openness.Software
{
    /// <summary>Ricerca ed elenco di blocchi, tipi di dato (UDT) e tabelle delle variabili in tutte le cartelle del programma.</summary>
    public static class ProgramNavigator
    {
        #region Ricerca

        public static PlcBlock FindBlock(PlcSoftware sw, string name, out PlcBlockGroup owner)
        {
            return FindBlock(sw.BlockGroup, name, out owner);
        }

        private static PlcBlock FindBlock(PlcBlockGroup group, string name, out PlcBlockGroup owner)
        {
            PlcBlock block = group.Blocks.Find(name);
            if (block != null)
            {
                owner = group;
                return block;
            }
            foreach (PlcBlockUserGroup sub in group.Groups)
            {
                block = FindBlock(sub, name, out owner);
                if (block != null)
                    return block;
            }
            owner = null;
            return null;
        }

        public static PlcType FindType(PlcSoftware sw, string name, out PlcTypeGroup owner)
        {
            return FindType(sw.TypeGroup, name, out owner);
        }

        private static PlcType FindType(PlcTypeGroup group, string name, out PlcTypeGroup owner)
        {
            PlcType type = group.Types.Find(name);
            if (type != null)
            {
                owner = group;
                return type;
            }
            foreach (PlcTypeUserGroup sub in group.Groups)
            {
                type = FindType(sub, name, out owner);
                if (type != null)
                    return type;
            }
            owner = null;
            return null;
        }

        public static PlcTagTable FindTagTable(PlcSoftware sw, string name, out PlcTagTableGroup owner)
        {
            return FindTagTable(sw.TagTableGroup, name, out owner);
        }

        private static PlcTagTable FindTagTable(PlcTagTableGroup group, string name, out PlcTagTableGroup owner)
        {
            PlcTagTable table = group.TagTables.Find(name);
            if (table != null)
            {
                owner = group;
                return table;
            }
            foreach (PlcTagTableUserGroup sub in group.Groups)
            {
                table = FindTagTable(sub, name, out owner);
                if (table != null)
                    return table;
            }
            owner = null;
            return null;
        }

        #endregion

        #region Cartelle

        /// <summary>Cartella blocchi da percorso "A/B/C", creata se manca; vuoto = radice "Program blocks".</summary>
        public static PlcBlockGroup GetOrCreateBlockGroup(PlcSoftware sw, string path)
        {
            PlcBlockGroup group = sw.BlockGroup;
            foreach (string part in FileUtil.SplitGroupPath(path))
                group = group.Groups.Find(part) ?? group.Groups.Create(part);
            return group;
        }

        public static PlcBlockGroup FindBlockGroup(PlcSoftware sw, string path)
        {
            PlcBlockGroup group = sw.BlockGroup;
            foreach (string part in FileUtil.SplitGroupPath(path))
            {
                group = group.Groups.Find(part);
                if (group == null)
                    return null;
            }
            return group;
        }

        public static PlcTypeGroup GetOrCreateTypeGroup(PlcSoftware sw, string path)
        {
            PlcTypeGroup group = sw.TypeGroup;
            foreach (string part in FileUtil.SplitGroupPath(path))
                group = group.Groups.Find(part) ?? group.Groups.Create(part);
            return group;
        }

        public static PlcTagTableGroup GetOrCreateTagTableGroup(PlcSoftware sw, string path)
        {
            PlcTagTableGroup group = sw.TagTableGroup;
            foreach (string part in FileUtil.SplitGroupPath(path))
                group = group.Groups.Find(part) ?? group.Groups.Create(part);
            return group;
        }

        /// <summary>Percorso "A/B" di una cartella utente (blocchi, tipi o tag table); "" per la radice.</summary>
        public static string GroupPath(IEngineeringObject group)
        {
            List<string> parts = new List<string>();
            IEngineeringObject current = group;
            while (true)
            {
                string name = current is PlcBlockUserGroup b ? b.Name
                            : current is PlcTypeUserGroup t ? t.Name
                            : current is PlcTagTableUserGroup g ? g.Name
                            : null;
                if (name == null)
                    break;
                parts.Insert(0, name);
                current = current.Parent;
            }
            return string.Join("/", parts);
        }

        /// <summary>Tutti i blocchi di una cartella (e sottocartelle), con il percorso della cartella che li contiene.</summary>
        public static IEnumerable<(PlcBlock Block, string Group)> BlocksIn(PlcBlockGroup group, string path)
        {
            foreach (PlcBlock b in group.Blocks)
                yield return (b, path);
            foreach (PlcBlockUserGroup sub in group.Groups)
                foreach (var item in BlocksIn(sub, path.Length == 0 ? sub.Name : path + "/" + sub.Name))
                    yield return item;
        }

        #endregion

        #region Elenco

        /// <summary>
        /// Elenco compatto di blocchi, UDT e tabelle delle variabili.
        /// filter: sottostringa o caratteri jolly (* ?) sul nome; kinds: FB, FC, OB, DB (GlobalDB e InstanceDB), UDT, TagTable;
        /// group: solo gli oggetti in questa cartella (e sottocartelle).
        /// </summary>
        public static List<ProgramItem> List(PlcSoftware sw, string filter, ICollection<string> kinds, string group)
        {
            Func<string, bool> match = NameMatcher(filter);
            Func<string, bool> kindOk = k =>
                kinds == null || kinds.Count == 0 ||
                kinds.Any(x => string.Equals(x, k, StringComparison.OrdinalIgnoreCase) ||
                               (string.Equals(x, "DB", StringComparison.OrdinalIgnoreCase) && k.EndsWith("DB", StringComparison.OrdinalIgnoreCase)));
            string groupPrefix = string.Join("/", FileUtil.SplitGroupPath(group));
            Func<string, bool> groupOk = g =>
                groupPrefix.Length == 0 || string.Equals(g, groupPrefix, StringComparison.OrdinalIgnoreCase) ||
                g.StartsWith(groupPrefix + "/", StringComparison.OrdinalIgnoreCase);

            List<ProgramItem> items = new List<ProgramItem>();
            foreach (var (b, g) in BlocksIn(sw.BlockGroup, ""))
            {
                string kind = b.GetType().Name;
                if (!kindOk(kind) || !groupOk(g) || !match(b.Name))
                    continue;
                items.Add(new ProgramItem { Kind = kind, Name = b.Name, Number = b.Number, Language = b.ProgrammingLanguage.ToString(), Group = g, Consistent = b.IsConsistent });
            }
            if (kindOk("UDT"))
                ListTypes(sw.TypeGroup, "", items, match, groupOk);
            if (kindOk("TagTable"))
                ListTagTables(sw.TagTableGroup, "", items, match, groupOk);
            return items;
        }

        private static void ListTypes(PlcTypeGroup group, string path, List<ProgramItem> items, Func<string, bool> match, Func<string, bool> groupOk)
        {
            foreach (PlcType t in group.Types)
                if (match(t.Name) && groupOk(path))
                    items.Add(new ProgramItem { Kind = "UDT", Name = t.Name, Group = path, Consistent = t.IsConsistent });
            foreach (PlcTypeUserGroup sub in group.Groups)
                ListTypes(sub, path.Length == 0 ? sub.Name : path + "/" + sub.Name, items, match, groupOk);
        }

        private static void ListTagTables(PlcTagTableGroup group, string path, List<ProgramItem> items, Func<string, bool> match, Func<string, bool> groupOk)
        {
            foreach (PlcTagTable t in group.TagTables)
                if (match(t.Name) && groupOk(path))
                    items.Add(new ProgramItem { Kind = "TagTable", Name = t.Name, Group = path, Tags = t.Tags.Count });
            foreach (PlcTagTableUserGroup sub in group.Groups)
                ListTagTables(sub, path.Length == 0 ? sub.Name : path + "/" + sub.Name, items, match, groupOk);
        }

        /// <summary>Confronto sul nome: vuoto = tutto; con * o ? = caratteri jolly; altrimenti sottostringa.</summary>
        public static Func<string, bool> NameMatcher(string filter)
        {
            if (string.IsNullOrWhiteSpace(filter))
                return _ => true;
            string f = filter.Trim();
            if (f.IndexOfAny(new[] { '*', '?' }) < 0)
                return n => n != null && n.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0;
            Regex rx = new Regex("^" + Regex.Escape(f).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase);
            return n => n != null && rx.IsMatch(n);
        }

        #endregion
    }
}
