using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    public sealed class BuildRaftSaveSection : ISaveSection
    {
        public string Id => "build.rafts";
        public int Version => 1;
        public int Order => SaveOrder.Build;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() => SaveRegistry.Register(new BuildRaftSaveSection());

        public JToken Capture()
        {
            var entries = new JArray();
            foreach (var raft in FieldRaft.All)
                if (raft != null) entries.Add(new JObject
                {
                    ["p"] = JToken.FromObject(SaveVectors.Write(raft.transform.position)),
                    ["r"] = JToken.FromObject(SaveVectors.Write(raft.transform.rotation)),
                    ["sail"] = raft.HasSail,
                });
            return entries;
        }

        public void Restore(JToken data, int version)
        {
            foreach (var raft in new List<FieldRaft>(FieldRaft.All))
                if (raft != null) raft.Clear();
            if (!(data is JArray entries)) return;
            foreach (var entry in entries)
                if (SaveVectors.TryRead(entry["p"]?.ToObject<float[]>(), out Vector3 position)
                    && SaveVectors.TryRead(entry["r"]?.ToObject<float[]>(), out Quaternion rotation))
                    FieldRaft.Build(position, rotation, entry.Value<bool?>("sail") == true);
        }
    }
}
