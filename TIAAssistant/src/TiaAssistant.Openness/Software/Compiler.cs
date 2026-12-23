using System.Collections.Generic;
using Siemens.Engineering;
using Siemens.Engineering.Compiler;
using TiaAssistant.Openness.Model;

namespace TiaAssistant.Openness.Software
{
    /// <summary>Compilazione di un blocco, di un UDT, di un technology object o dell'intero software PLC.</summary>
    public static class Compiler
    {
        private const int MaxLines = 300;

        /// <param name="verbose">false: solo errori e avvisi; true: anche i messaggi informativi.</param>
        public static CompileReport Compile(IEngineeringServiceProvider target, string label, bool verbose = false)
        {
            CompileReport report = new CompileReport { Target = label };
            ICompilable compilable = target.GetService<ICompilable>();
            if (compilable == null)
            {
                report.State = "NotCompilable";
                return report;
            }
            CompilerResult result = compilable.Compile();
            report.State = result.State.ToString();
            report.Errors = result.ErrorCount;
            report.Warnings = result.WarningCount;
            Collect(result.Messages, report, 0, verbose);
            return report;
        }

        //Albero dei messaggi del compilatore -> righe "[Stato] percorso: descrizione" (indentate per livello)
        private static void Collect(CompilerResultMessageComposition messages, CompileReport report, int depth, bool verbose)
        {
            foreach (CompilerResultMessage m in messages)
            {
                if (report.Messages.Count >= MaxLines)
                {
                    report.Truncated = true;
                    return;
                }
                bool relevant = verbose || m.State == CompilerResultState.Error || m.State == CompilerResultState.Warning;
                bool hasText = !string.IsNullOrWhiteSpace(m.Description) || !string.IsNullOrWhiteSpace(m.Path);
                if (relevant && hasText)
                    report.Messages.Add(new string(' ', depth * 2) + "[" + m.State + "] " + m.Path +
                                        (string.IsNullOrWhiteSpace(m.Description) ? "" : ": " + m.Description));
                Collect(m.Messages, report, depth + 1, verbose);
            }
        }

        public static bool Passed(CompileReport report)
        {
            return report == null || report.Errors == 0;
        }

        public static List<string> Summary(CompileReport report)
        {
            return new List<string> { report.Target + ": " + report.State + " (" + report.Errors + " errori, " + report.Warnings + " avvisi)" };
        }
    }
}
