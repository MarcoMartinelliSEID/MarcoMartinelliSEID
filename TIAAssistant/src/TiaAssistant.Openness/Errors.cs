using System;

namespace TiaAssistant.Openness
{
    public static class Errors
    {
        /// <summary>Messaggio leggibile, comprese le eccezioni interne (Openness annida spesso la causa reale).</summary>
        public static string Text(Exception ex)
        {
            string text = ex.Message;
            Exception inner = ex.InnerException;
            int depth = 0;
            while (inner != null && depth++ < 3)
            {
                if (!text.Contains(inner.Message))
                    text += " | " + inner.Message;
                inner = inner.InnerException;
            }
            if (text.IndexOf("Security", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0)
                text += " | Confermare in TIA Portal la richiesta di accesso Openness (\"Yes to all\") oppure registrare l'eseguibile con tools\\Register-OpennessAllowList.ps1.";
            return text;
        }
    }
}
