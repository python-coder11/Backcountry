using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Backcountry
{
    public sealed class PhysicsLab : IDisposable
    {
        readonly SkiTuning defaults;
        readonly string folder;
        readonly SkiTuning[] slots = new SkiTuning[2];
        Telemetry recording;
        string ride;
        public SkiTuning Live { get; }
        public bool Open { get; set; }
        public bool Recording => recording != null;
        public float Seconds => recording?.Seconds ?? 0;
        public string Status { get; private set; } = "Tune, save A and B, then compare.";
        public SkiTrial.Result[] Results { get; private set; }

        public PhysicsLab(SkiTuning tuning, string directory)
        {
            defaults = tuning;
            folder = directory;
            Live = Object.Instantiate(tuning);
            for (int i = 0; i < slots.Length; i++)
            {
                if (!File.Exists(PathFor(i))) continue;
                var preset = Object.Instantiate(tuning);
                if (Try(() => {
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(PathFor(i)), preset);
                    if (!preset.Valid()) throw new InvalidDataException();
                })) slots[i] = preset;
                else Object.Destroy(preset);
            }
        }

        string PathFor(int slot) => Path.Combine(folder, slot == 0 ? "A.json" : "B.json");
        public bool Saved(int slot) => slots[slot] != null;

        bool Try(Action work)
        {
            try
            {
                Directory.CreateDirectory(folder);
                work();
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                e is ArgumentException || e is InvalidDataException)
            {
                Status = "Check Lab files and permissions.";
                Debug.LogWarning($"Physics Lab: {e.Message}");
                return false;
            }
        }

        public void Save(int slot)
        {
            if (!Live.Valid())
            {
                Status = "Values outside preset limits";
                return;
            }
            string path = PathFor(slot);
            if (!Try(() => {
                File.WriteAllText(path + ".tmp", JsonUtility.ToJson(Live, true));
                if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
                else File.Move(path + ".tmp", path);
            })) return;

            if (Saved(slot)) Object.Destroy(slots[slot]);
            slots[slot] = Object.Instantiate(Live);
            Results = null;
            Status = slot == 0 ? "Saved A" : "Saved B";
        }

        public void Load(int slot)
        {
            if (Recording || (slot >= 0 && !Saved(slot))) return;
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(slot < 0 ? defaults : slots[slot]), Live);
            Status = slot < 0 ? "Restored project settings" : slot == 0 ? "Loaded A" : "Loaded B";
        }

        public void StartRecording(string course)
        {
            if (Recording) return;
            ride = course;
            recording = new Telemetry(Live, 120);
            Status = "Recording at 120 Hz";
        }

        public void Sample(SkiMotor motor, SkiInput input)
        {
            if (!Recording || recording.Full) return;
            recording.Sample(motor, input);
            if (recording.Full) StopRecording();
        }

        string Output(string name) => Path.Combine(folder, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") + "-" + name);

        public void StopRecording()
        {
            if (!Recording) return;
            if (recording.Seconds > 0 && !Try(() => recording.Write(Output(ride)))) return;
            Status = recording.Seconds > 0 ? $"Saved {recording.Seconds:F1} s in PhysicsLab" : "No skiing ticks recorded";
            recording = null;
        }

        public void ClearResults() => Results = null;

        public void Compare(Trial trial, Snowfield snow)
        {
            if (!Saved(0) || !Saved(1)) return;
            var scores = new SkiTrial.Result[2];
            string path = Output(trial.ToString());
            if (!Try(() => {
                for (int i = 0; i < 2; i++)
                {
                    var log = new Telemetry(slots[i], SkiTrial.Ticks / SkiTrial.Hz);
                    scores[i] = SkiTrial.Measure(trial, snow, slots[i], log);
                    log.Write(path + (i == 0 ? "-A" : "-B"));
                }
            })) return;
            Results = scores;
            Status = "Saved A/B traces in PhysicsLab";
        }

        public void Dispose()
        {
            StopRecording();
            Object.Destroy(Live);
            foreach (var preset in slots) if (preset) Object.Destroy(preset);
        }
    }
}
