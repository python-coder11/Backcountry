using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Process = System.Diagnostics.Process;

namespace Backcountry
{
    public sealed partial class SkiRun
    {
        const int MovieHz = 120;
        const int MovieLimit = MovieHz * 600;
        (SkierPoseState pose, float impact, int weather)[] take;
        int ticks;
        public bool RecordingMovie { get; private set; }
        public bool RenderingMovie => originalSettings != null;
        public string MovieStatus { get; private set; } = "";
        public string MoviePath { get; private set; }
        public float MovieSeconds => ticks / (float)MovieHz;
        internal int movieShot, movieRate = 1;
        internal bool fullHD;
        internal static readonly string[] Shots = { "Chase", "Wide follow", "First person" };
        internal static readonly int[] Rates = { 24, 30, 60 };

        GameSettings originalSettings;
        GraphicsQuality originalQuality;
        ChaseCamera originalView;
        SkiTracks originalTracks;
        bool originalFirst, background;
        float captureStep;
        RenderTexture film;
        Texture2D pixels;
        Process writer;
        byte[] rgba, pcm;
        float[] stereo;
        int frame, frames, stride;
        string pendingPath;

        public void ToggleMovie()
        {
            if (RenderingMovie || StartIndex >= 0 || Replay.HasValue) return;
            if (RecordingMovie || ticks != 0)
            {
                RecordingMovie = false;
                State = Phase.Paused;
                menu.Open(MenuScreen.Movie);
                return;
            }
            take ??= new (SkierPoseState, float, int)[MovieLimit];
            RecordingMovie = true;
            MovieStatus = "";
            if (MenuOpen) ResumePlay();
        }

        internal void DiscardMovie()
        {
            ticks = 0;
            MovieStatus = "";
        }

        void RecordTick()
        {
            if (!RecordingMovie) return;
            take[ticks++] = (currPose, landing, Settings.weather);
            if (ticks == MovieLimit || State != Phase.Skiing) ToggleMovie();
        }

        public void ExportMovie()
        {
            if (RenderingMovie || RecordingMovie || State != Phase.Paused || ticks == 0 || StartIndex >= 0) return;
            int height = fullHD ? 1080 : 2160, width = height * 16 / 9, fps = Rates[movieRate];
            stride = MovieHz / fps;
            frames = (ticks + stride - 1) / stride;
            frame = -4; // Warm the render target and motion vectors before encoding.
            originalSettings = Settings;
            originalQuality = Quality;
            originalView = view;
            originalFirst = FirstPerson;
            captureStep = Time.captureDeltaTime;
            background = Application.runInBackground;
            try
            {
                string folder = capture?.Folder ?? (isTestRunner ? Path.GetFullPath("Captures") :
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Movies", "Backcountry"));
                Directory.CreateDirectory(folder);
                pendingPath = Path.Combine(folder, $".render-{Guid.NewGuid():N}.mov");
                string helper = Application.isEditor ? Path.GetFullPath("Builds/SkiMovie") :
                    Path.Combine(Application.dataPath, "Helpers", "SkiMovie");
                writer = Process.Start(new System.Diagnostics.ProcessStartInfo(helper,
                    $"\"{pendingPath}\" {width} {height} {fps} {frames}") {
                    UseShellExecute = false, RedirectStandardInput = true
                });
                film = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                if (!film.Create()) throw new IOException("Movie render target unavailable");
                chase.targetTexture = film;
                pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
                rgba = new byte[width * height * 4];
                stereo = new float[96000 / fps];
                pcm = new byte[stereo.Length * sizeof(float)];
                Settings = JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(originalSettings));
                Settings.ApplyPreset(GraphicsPreset.Ultra);
                Settings.cameraMovement *= .5f;
                Quality = new GraphicsQuality(visuals, Settings);
                Quality.BindScene(chase, sceneVolume, false, true);
                view = new ChaseCamera(chase, movieShot == 1 ? 9f : 4.65f);
                ApplyPerspective(movieShot == 2);
                Time.captureFramerate = fps;
                Application.runInBackground = true;
                sound.SetOffline(true);
                mountain.WarmupStreaming(take[0].pose.Position, Quality.EffectiveShadowDistance, Quality.LodBias);
                var filmTracks = new SkiTracks(transform, visuals && visuals.skiTracks ? visuals.skiTracks : alpine);
                originalTracks = tracks;
                originalTracks.Root.SetActive(false);
                tracks = filmTracks;
                spray.Clear();
                snap = true;
            }
            catch (Exception e) { FinishMovie(e); }
        }

        SkierPoseState FilmPose()
        {
            int index = Mathf.Max(0, frame) * stride;
            Settings.weather = take[index].weather;
            if (frame >= 0)
                for (int i = index; i < Mathf.Min(ticks, index + stride); i++)
                    landing = Mathf.Max(landing, take[i].impact);
            return take[index].pose;
        }

        // Read the completed previous frame. A slow GPU or encoder can stall here without skipping a tick.
        void WriteMovieFrame()
        {
            try
            {
                if (Keys?.escapeKey.wasPressedThisFrame == true || Gamepad.current?.buttonEast.wasPressedThisFrame == true)
                {
                    FinishMovie();
                    return;
                }
                if (frame < 0) { frame++; return; }
                if (writer.HasExited) throw new IOException($"Encoder stopped ({writer.ExitCode})");
                var prior = RenderTexture.active;
                try
                {
                    RenderTexture.active = film;
                    pixels.ReadPixels(new Rect(0, 0, film.width, film.height), 0, 0, false);
                    pixels.GetRawTextureData<byte>().CopyTo(rgba);
                }
                finally { RenderTexture.active = prior; }
                sound.RenderStereo(stereo);
                Buffer.BlockCopy(stereo, 0, pcm, 0, pcm.Length);
                Stream output = writer.StandardInput.BaseStream;
                output.Write(rgba, 0, rgba.Length);
                output.Write(pcm, 0, pcm.Length);
                if (++frame < frames) return;
                writer.StandardInput.Close();
                if (!writer.WaitForExit(65000) || writer.ExitCode != 0 || new FileInfo(pendingPath).Length == 0)
                    throw new IOException("Movie encoding failed. Check free disk space.");
                string path = Path.Combine(Path.GetDirectoryName(pendingPath), $"Backcountry-{DateTime.Now:yyyyMMdd-HHmmss-fff}.mov");
                File.Move(pendingPath, path);
                MoviePath = path;
                FinishMovie(saved: true);
            }
            catch (Exception e) { FinishMovie(e); }
        }

        public void CancelMovie() { if (RenderingMovie) FinishMovie(); }

        void FinishMovie(Exception error = null, bool saved = false)
        {
            if (error != null) UnityEngine.Debug.LogException(error);
            MovieStatus = error != null ? "Export failed. Check disk space and retry." :
                saved ? Path.GetFileName(MoviePath) : "Export canceled. Take kept.";
            try
            {
                if (writer != null && !writer.HasExited) { writer.Kill(); writer.WaitForExit(2000); }
                writer?.Dispose();
                if (!saved && pendingPath != null) File.Delete(pendingPath);
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning(e.Message); }
            writer = null;
            pendingPath = null;
            Time.captureDeltaTime = captureStep;
            Application.runInBackground = background;
            chase.targetTexture = null;
            if (film) { film.Release(); Destroy(film); }
            if (pixels) Destroy(pixels);
            rgba = pcm = null;
            stereo = null;
            Settings = originalSettings;
            originalSettings = null;
            Quality = originalQuality;
            view = originalView;
            ApplyPerspective(originalFirst);
            Quality.BindScene(chase, sceneVolume, false, IsAutomated);
            sound.SetOffline(false);
            if (originalTracks != null)
            {
                Destroy(tracks.Root.GetComponent<MeshFilter>().sharedMesh);
                Destroy(tracks.Root);
                tracks = originalTracks;
                originalTracks = null;
                tracks.Root.SetActive(true);
            }
            spray.Clear();
            mountain.WarmupStreaming(currPose.Position, Quality.EffectiveShadowDistance, Quality.LodBias);
            snap = true;
        }

        void DrawFilm()
        {
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), film, ScaleMode.ScaleToFit);
            GUI.Box(new Rect((Screen.width - 380) / 2, Screen.height - 68, 380, 38),
                $"ULTRA   •   {Mathf.Max(frame, 0) * 100 / frames}%   •   {Rates[movieRate]} FPS   •   ESC TO CANCEL");
        }
    }
}
