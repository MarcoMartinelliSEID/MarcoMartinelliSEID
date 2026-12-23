using System.Collections.Generic;

namespace TiaAssistant.Openness.Model
{
    /// <summary>Esito di un'operazione su piu' oggetti (blocchi, UDT, tag table, technology object).</summary>
    public sealed class OperationResult
    {
        public bool Ok { get; set; } = true;
        public string Project { get; set; }
        public string Plc { get; set; }
        public string Folder { get; set; }
        public List<string> Messages { get; set; } = new List<string>();
        public List<ItemResult> Items { get; set; } = new List<ItemResult>();

        public OperationResult Finish()
        {
            foreach (ItemResult i in Items)
                if (!i.Ok)
                    Ok = false;
            return this;
        }
    }

    public sealed class ItemResult
    {
        public string Name { get; set; }
        public string Kind { get; set; }
        /// <summary>Azione eseguita (CREATO, SOVRASCRITTO, GENERATO, ELIMINATO, ...), usata anche nel registro attivita'.</summary>
        public string Action { get; set; }
        public bool Ok { get; set; }
        public string Group { get; set; }
        public string State { get; set; }
        public string Backup { get; set; }
        public List<string> Files { get; set; }
        public List<string> Messages { get; set; } = new List<string>();
        public CompileReport Compile { get; set; }

        public ItemResult Fail(string message)
        {
            Ok = false;
            Messages.Add(message);
            return this;
        }
    }

    public sealed class CompileReport
    {
        public string Target { get; set; }
        public string State { get; set; }
        public int Errors { get; set; }
        public int Warnings { get; set; }
        public bool Truncated { get; set; }
        public List<string> Messages { get; set; } = new List<string>();
    }

    public sealed class PlcInfo
    {
        public string Name { get; set; }
        public string Device { get; set; }
        public string DeviceItem { get; set; }
        public string DeviceGroup { get; set; }
        public string Type { get; set; }
    }

    public sealed class ProgramItem
    {
        public string Kind { get; set; }
        public string Name { get; set; }
        public int? Number { get; set; }
        public string Language { get; set; }
        public string Group { get; set; }
        public bool? Consistent { get; set; }
        public int? Tags { get; set; }
    }

    public sealed class TagInfo
    {
        public string Table { get; set; }
        public string Name { get; set; }
        public string DataType { get; set; }
        public string Address { get; set; }
        public string Comment { get; set; }
    }
}
