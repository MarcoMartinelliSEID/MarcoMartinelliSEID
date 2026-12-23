using System;
using System.Collections.Generic;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Tags;
using TiaAssistant.Openness.Model;

namespace TiaAssistant.Openness.Software
{
    /// <summary>Lettura compatta delle variabili PLC (nome, tipo, indirizzo, commento): molto piu' leggera dell'XML esportato.</summary>
    public static class TagReader
    {
        public static List<TagInfo> Read(PlcSoftware sw, string tableFilter, string nameFilter, bool withComments, int max, out bool truncated)
        {
            List<TagInfo> list = new List<TagInfo>();
            truncated = false;
            Func<string, bool> tableOk = ProgramNavigator.NameMatcher(tableFilter);
            Func<string, bool> tagOk = ProgramNavigator.NameMatcher(nameFilter);
            Scan(sw.TagTableGroup, list, tableOk, tagOk, withComments, max, ref truncated);
            return list;
        }

        private static void Scan(PlcTagTableGroup group, List<TagInfo> list, Func<string, bool> tableOk, Func<string, bool> tagOk,
            bool withComments, int max, ref bool truncated)
        {
            foreach (PlcTagTable table in group.TagTables)
            {
                if (!tableOk(table.Name))
                    continue;
                foreach (PlcTag tag in table.Tags)
                {
                    //filtro anche sull'indirizzo: "%I10" trova gli ingressi del byte 10
                    string address = tag.LogicalAddress;
                    if (!tagOk(tag.Name) && !tagOk(address))
                        continue;
                    if (list.Count >= max)
                    {
                        truncated = true;
                        return;
                    }
                    list.Add(new TagInfo
                    {
                        Table = table.Name,
                        Name = tag.Name,
                        DataType = tag.DataTypeName,
                        Address = address,
                        Comment = withComments ? Text(tag.Comment) : null
                    });
                }
            }
            foreach (PlcTagTableUserGroup sub in group.Groups)
            {
                if (truncated)
                    return;
                Scan(sub, list, tableOk, tagOk, withComments, max, ref truncated);
            }
        }

        /// <summary>Primo testo non vuoto di un testo multilingua.</summary>
        public static string Text(MultilingualText text)
        {
            if (text == null)
                return null;
            foreach (MultilingualTextItem item in text.Items)
                if (!string.IsNullOrWhiteSpace(item.Text))
                    return item.Text;
            return null;
        }
    }
}
