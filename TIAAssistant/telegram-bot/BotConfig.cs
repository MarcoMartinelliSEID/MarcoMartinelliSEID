using System.Collections.Generic;
using System.IO;
using TiaAssistant.Common.IO;
using TiaAssistant.Common.Json;

namespace TiaAssistant.Bot
{
    /// <summary>config\telegram.json (non versionato: contiene il token del bot).</summary>
    public sealed class BotConfig
    {
        public string Token { get; set; }

        /// <summary>Chat autorizzate. Se vuoto, la prima chat che invia /start viene associata.</summary>
        public List<long> AllowedChatIds { get; set; } = new List<long>();

        /// <summary>Avvisi automatici quando Claude attende input o termina il lavoro.</summary>
        public bool Notify { get; set; } = true;

        /// <summary>Minuti di registro inviati da /log senza argomenti.</summary>
        public int DefaultLogMinutes { get; set; } = 60;

        public static string FilePath => Path.Combine(Workspace.Root, "config", "telegram.json");

        public static BotConfig Load()
        {
            return JsonUtil.ReadFile<BotConfig>(FilePath) ?? new BotConfig();
        }

        public void Save()
        {
            JsonUtil.WriteFile(FilePath, this);
        }
    }
}
