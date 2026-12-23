using System;
using TiaAssistant.Common.IO;
using TiaAssistant.Common.Json;
using TiaAssistant.Common.Logging;

namespace TiaAssistant.Common.Config
{
    /// <summary>Configurazione locale (config\tia-assistant.json). Ogni campo assente prende il valore predefinito.</summary>
    public sealed class AssistantConfig
    {
        /// <summary>Cartella delle DLL Openness (Siemens.Engineering.*.dll).</summary>
        public string OpennessFolder { get; set; } = @"C:\Program Files\Siemens\Automation\Portal V21\PublicAPI\V21\net48";

        /// <summary>Nome del PLC usato quando un tool non indica "plc" (vuoto: unico PLC del progetto).</summary>
        public string DefaultPlc { get; set; } = "";

        /// <summary>Prima di sovrascrivere un blocco esistente lo si esporta in workspace\backup.</summary>
        public bool BackupBeforeOverwrite { get; set; } = true;

        /// <summary>Raggruppa le modifiche in una transazione: in TIA Portal si annullano con un solo Undo.</summary>
        public bool UseTransactions { get; set; } = true;

        /// <summary>Estensione dell'archivio di progetto.</summary>
        public string ArchiveExtension { get; set; } = ".zap21";

        private static AssistantConfig current;

        public static AssistantConfig Current
        {
            get
            {
                if (current == null)
                    current = Load();
                return current;
            }
        }

        private static AssistantConfig Load()
        {
            try
            {
                AssistantConfig cfg = JsonUtil.ReadFile<AssistantConfig>(Workspace.ConfigFile);
                if (cfg != null)
                    return cfg;
            }
            catch (Exception ex)
            {
                Log.Warn("Configurazione non leggibile (" + Workspace.ConfigFile + "), uso i valori predefiniti: " + ex.Message);
            }
            return new AssistantConfig();
        }
    }
}
