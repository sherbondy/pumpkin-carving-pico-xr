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

        public void RequestIslandCheck()
        {
            if (Pumpkin == null || Pumpkin.Canvas == null) return;
            if (m_InFlight) { m_Pending = true; return; }
            m_InFlight = true;
            var shape = Pumpkin.Shape;
            Pumpkin.Canvas.RequestCutReadback(bytes =>
            {
                if (bytes == null) { m_InFlight = false; return; }
                Task.Run(() =>
                {
                    try
                    {
                        var islands = IslandDetector.Find(bytes, CarveCanvas.ReadbackWidth, CarveCanvas.ReadbackHeight);
                        var chunks = new List<ChunkData>();
                        foreach (var isl in islands)
                            if (isl.Count > 0) chunks.Add(ChunkBuilder.Build(shape, isl, CarveCanvas.ReadbackWidth, CarveCanvas.ReadbackHeight));
                        m_MainThread.Enqueue(() => Apply(islands, chunks));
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

        void Apply(List<Island> islands, List<ChunkData> chunks)
        {
            if (islands.Count > 0 && Pumpkin != null && Pumpkin.Canvas != null)
            {
                var tex = IslandDetector.ToTexture(islands, CarveCanvas.ReadbackWidth, CarveCanvas.ReadbackHeight);
                Pumpkin.Canvas.StampTexture(tex, BrushStroke.Cut(0f));
                ObjectUtil.SafeDestroy(tex);

                int popped = 0;
                Vector3 where = transform.position;
                foreach (var data in chunks)
                {
                    if (data.Positions.Count < 3) continue;
                    if (data.IsLid && Lid == null)
                    {
                        SpawnLid(data);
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
            StartCoroutine(MoveLidAside(0.9f));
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
            LidOn = true;
            Pumpkin.LidRemoved = false;
        }
    }
}
