using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Turns finished cuts into physical pieces. After a cutting stroke the cut channel is read
    /// back, disconnected islands are found on a worker thread, and each becomes a chunk that pops
    /// out. A piece that contains the stem becomes the lid.
    /// </summary>
    [RequireComponent(typeof(Pumpkin))]
    public sealed class PumpkinCarver : MonoBehaviour
    {
        public Pumpkin Pumpkin { get; private set; }
        public PumpkinChunk Lid { get; private set; }
        /// <summary>The lid's patch of the shell (for saving it back in place).</summary>
        public Island LidIsland { get; private set; }
        /// <summary>The next lid found stays seated (a saved pumpkin being loaded) instead of being set aside.</summary>
        public bool SeatNextLid { get; set; }
        public bool LidOn { get; private set; } = true;
        public bool Busy => m_InFlight;
        public event Action<int, Vector3> PiecesPopped;
        public event Action LidFreed;

        /// <summary>Where removed lids rest, relative to the pumpkin's parent.</summary>
        public Transform LidRestParent { get; set; }

        bool m_InFlight, m_Pending;
        readonly ConcurrentQueue<Action> m_MainThread = new ConcurrentQueue<Action>();
        Pose m_LidHomeLocal;   // lid pose in the pumpkin's local space when seated

        void Awake() => Pumpkin = GetComponent<Pumpkin>();

        /// <summary>
        /// Looks for pieces the latest cuts have freed (in 3D, so slanted cuts count): the volume is
        /// read back at half resolution, connected flesh is found on a worker thread, and each
        /// separated piece is removed from the wall and pops out as a chunk.
        /// </summary>
        public void RequestIslandCheck()
        {
            if (Pumpkin == null || Pumpkin.Canvas == null) return;
            if (m_InFlight) { m_Pending = true; return; }
            m_InFlight = true;
            var shape = Pumpkin.Shape;
            var canvas = Pumpkin.Canvas;
            int restores = canvas.RestoreCount;
            canvas.Flush();
            canvas.Volume.RequestSolidCells(cells =>
            {
                if (cells == null) { Finish(); return; }
                Task.Run(() =>
                {
                    try
                    {
                        var found = IslandDetector.FindInVolume(cells, CarveVolume.DW, CarveVolume.DH, CarveVolume.DD);
                        if (DebugDumpDir != null) DumpCells(cells, found);
                        var chunks = new List<ChunkData>();
                        foreach (var isl in found.Pieces)
                            chunks.Add(ChunkBuilder.Build(shape, isl, CarveVolume.DW, CarveVolume.DH));
                        m_MainThread.Enqueue(() => Apply(found, chunks, restores));
                    }
                    catch (Exception e)
                    {
                        m_MainThread.Enqueue(() => { Debug.LogException(e); Finish(); });
                    }
                });
            });
        }

        void Update()
        {
            while (m_MainThread.TryDequeue(out var a)) a();
        }

        /// <summary>Testing: writes each island search's solid cells (per column: solid count, piece) as a PGM.</summary>
        public static string DebugDumpDir;
        static int s_Dump;

        static void DumpCells(float[] cells, IslandDetector.VolumeResult found)
        {
            int w = CarveVolume.DW, h = CarveVolume.DH, d = CarveVolume.DD;
            var sb = new System.Text.StringBuilder();
            var bytes = new List<byte>();
            var header = System.Text.Encoding.ASCII.GetBytes($"P6\n{w} {h}\n255\n");
            bytes.AddRange(header);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int solid = 0, piece = 0;
                for (int z = 0; z < d; z++)
                {
                    int i = z * w * h + y * w + x;
                    if (cells[i] > 0.5f) solid++;
                    if (found.Labels[i] == 2) piece++;
                }
                bytes.Add((byte)(solid * 255 / d));
                bytes.Add((byte)(piece > 0 ? 255 : 0));
                bytes.Add((byte)(solid == d ? 255 : 0));
            }
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(DebugDumpDir, $"cells_{s_Dump:00}.ppm"), bytes.ToArray());
            // Every depth layer, top to bottom (outer skin first): white flesh, black cut, red cut-free.
            var layers = new List<byte>(System.Text.Encoding.ASCII.GetBytes($"P6\n{w} {h * d}\n255\n"));
            for (int z = 0; z < d; z++)
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = z * w * h + y * w + x;
                bool solid = cells[i] > 0.5f;
                bool piece = found.Labels[i] == 2;
                layers.Add((byte)(solid ? 255 : 0)); layers.Add((byte)(solid && !piece ? 255 : 0)); layers.Add((byte)(solid && !piece ? 255 : 0));
            }
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(DebugDumpDir, $"layers_{s_Dump++:00}.ppm"), layers.ToArray());
        }

        void Apply(IslandDetector.VolumeResult found, List<ChunkData> chunks, int restores)
        {
            var canvas = Pumpkin != null ? Pumpkin.Canvas : null;
            // An undo or a regrow since the read could have joined a piece back on: look again.
            if (canvas == null || canvas.RestoreCount != restores) { m_Pending = canvas != null; Finish(); return; }
            int removed = 0;
            foreach (var b in found.Labels) if (b == 2) removed++;
            bool anyRemoved = removed > 0;
            Debug.Log($"[Islands] components={found.Components} pieces={found.Pieces.Count} removedCells={removed}");
            if (anyRemoved)
            {
                canvas.Volume.ClearIslands(found.Labels);
                int popped = 0;
                Vector3 where = transform.position;
                for (int i = 0; i < chunks.Count; i++)
                {
                    var data = chunks[i];
                    if (data.Positions.Count < 3) continue;
                    if (data.IsLid && Lid == null)
                    {
                        SpawnLid(data);
                        LidIsland = found.Pieces[i];
                        Pumpkin.SetLidMask(found.Pieces[i], CarveVolume.DW, CarveVolume.DH);
                    }
                    else
                    {
                        var c = PumpkinChunk.Spawn(Pumpkin, data, true);
                        where = c.transform.position;
                        CarveFX.Instance?.Burst(c.transform.position, Pumpkin.transform.TransformDirection(data.OutwardNormal), 18);
                    }
                    popped++;
                }
                if (popped > 0) PiecesPopped?.Invoke(popped, where);
            }
            Finish();
        }

        void Finish()
        {
            m_InFlight = false;
            if (m_Pending)
            {
                m_Pending = false;
                RequestIslandCheck();
            }
        }

        // ---- Lid --------------------------------------------------------------------------------

        void SpawnLid(ChunkData data)
        {
            var lid = PumpkinChunk.Spawn(Pumpkin, data, false);
            lid.Persistent = true;
            lid.transform.SetParent(transform, true);
            m_LidHomeLocal = new Pose(lid.transform.localPosition, lid.transform.localRotation);
            // The stem comes away with the lid.
            if (Pumpkin.StemPivot != null) Pumpkin.StemPivot.SetParent(lid.transform, true);
            Lid = lid;
            Pumpkin.LidRemoved = true;
            LidFreed?.Invoke();
            if (SeatNextLid) { SeatNextLid = false; LidOn = true; }
            else StartCoroutine(MoveLidAside(0.9f));
        }

        public Vector3 LidRestWorld()
        {
            var away = -Vector3.ProjectOnPlane(Camera.main != null ? Camera.main.transform.right : Vector3.right, Vector3.up).normalized;
            float side = Pumpkin.Shape.Rxz * transform.lossyScale.x + 0.09f;
            var basePos = transform.position + away * side;
            basePos.y = transform.position.y - Pumpkin.BottomOffset * transform.lossyScale.y + 0.03f;
            return basePos;
        }

        public IEnumerator MoveLidAside(float duration)
        {
            if (Lid == null) yield break;
            LidOn = false;
            var t = Lid.transform;
            t.SetParent(LidRestParent != null ? LidRestParent : transform.parent, true);
            Vector3 start = t.position;
            Quaternion startRot = t.rotation;
            Vector3 end = LidRestWorld();
            Quaternion endRot = Quaternion.AngleAxis(-28f, Vector3.Cross(Vector3.up, end - transform.position).normalized) * startRot;
            float lift = 0.14f;
            for (float a = 0f; a < 1f; a += Time.deltaTime / duration)
            {
                float e = MathUtil.EaseInOutCubic(a);
                var p = Vector3.Lerp(start, end, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * lift;
                t.SetPositionAndRotation(p, Quaternion.Slerp(startRot, endRot, e));
                yield return null;
            }
            t.SetPositionAndRotation(end, endRot);
            AudioDirector.Instance?.Play(Sfx.Thunk, end, 0.9f);
        }

        public IEnumerator LiftLid(float height, float duration)
        {
            if (Lid == null) yield break;
            LidOn = false;
            var t = Lid.transform;
            t.SetParent(transform, true);
            Vector3 start = t.localPosition;
            Quaternion startRot = t.localRotation;
            Vector3 end = m_LidHomeLocal.position + Vector3.up * height / Mathf.Max(0.001f, transform.lossyScale.y);
            Quaternion endRot = m_LidHomeLocal.rotation * Quaternion.Euler(0f, 0f, 14f);
            for (float a = 0f; a < 1f; a += Time.deltaTime / duration)
            {
                float e = MathUtil.EaseInOutCubic(a);
                t.localPosition = Vector3.Lerp(start, end, e);
                t.localRotation = Quaternion.Slerp(startRot, endRot, e);
                yield return null;
            }
        }

        public IEnumerator SeatLid(float duration)
        {
            if (Lid == null) yield break;
            var t = Lid.transform;
            t.SetParent(transform, true);
            Vector3 start = t.localPosition;
            Quaternion startRot = t.localRotation;
            for (float a = 0f; a < 1f; a += Time.deltaTime / duration)
            {
                float e = MathUtil.EaseInOutCubic(a);
                t.localPosition = Vector3.Lerp(start, m_LidHomeLocal.position, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.03f;
                t.localRotation = Quaternion.Slerp(startRot, m_LidHomeLocal.rotation, e);
                yield return null;
            }
            t.localPosition = m_LidHomeLocal.position;
            t.localRotation = m_LidHomeLocal.rotation;
            LidOn = true;
            AudioDirector.Instance?.Play(Sfx.Thunk, t.position, 1.15f);
        }

        /// <summary>Forget the lid (new pumpkin / reset).</summary>
        public void ResetLid()
        {
            Pumpkin.SetLidMask(null, 0, 0);
            if (Lid != null)
            {
                if (Pumpkin.StemPivot != null && Pumpkin.StemPivot.parent == Lid.transform)
                {
                    Pumpkin.StemPivot.SetParent(transform, false);
                    Pumpkin.StemPivot.localPosition = Vector3.zero;
                    Pumpkin.StemPivot.localRotation = Quaternion.identity;
                }
                ObjectUtil.SafeDestroy(Lid.gameObject);
            }
            Lid = null;
            LidIsland = null;
            LidOn = true;
            Pumpkin.LidRemoved = false;
        }
    }
}
