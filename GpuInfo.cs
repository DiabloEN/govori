using System;
using System.Collections.Generic;

namespace Govori
{
    internal sealed class GpuInfo
    {
        internal readonly string State, Name, Capability, Model, Reason, Failure;
        internal readonly bool Cached;
        internal readonly int VideoMemory, Driver;

        internal GpuInfo(Dictionary<string, object> record)
        {
            State = Read(record, "state");
            Name = Read(record, "name");
            Capability = Read(record, "capability");
            Model = Read(record, "model");
            Reason = Read(record, "reason");
            if (!Ready) Failure = new Diagnostic("GPU-" + (State ?? "PROBE").Replace('_', '-').ToUpperInvariant(),
                Reason ?? "Не удалось проверить состояние видеокарты.", Read(record, "detail")).Message;
            Int32.TryParse(Read(record, "mib"), out VideoMemory);
            Int32.TryParse(Read(record, "driver"), out Driver);
            Boolean.TryParse(Read(record, "cached"), out Cached);
        }

        internal GpuInfo(string failure) { State = "error"; Reason = Diagnostic.Summary(failure); Failure = failure; }
        internal bool Ready { get { return State == "ready"; } }

        internal string ButtonLabel
        {
            get
            {
                if (String.IsNullOrEmpty(Name)) return "NVIDIA · GPU";
                string label = Name.Replace("NVIDIA ", "").Replace("GeForce ", "");
                return (label.Length > 19 ? label.Substring(0, 18) + "…" : label) + " · GPU";
            }
        }

        private static string Read(Dictionary<string, object> record, string field)
        {
            object value;
            return record.TryGetValue(field, out value) ? Convert.ToString(value) : null;
        }
    }
}
