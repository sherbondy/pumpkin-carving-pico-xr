using System;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Runs one queued action at the very end of LateUpdate (tests): after HandVisuals has queued
    /// this frame's hands, so a capture taken here includes them.
    /// </summary>
    [DefaultExecutionOrder(32001)]
    public sealed class LateStepper : MonoBehaviour
    {
        public Action Pending;

        void LateUpdate()
        {
            var p = Pending;
            Pending = null;
            p?.Invoke();
        }
    }
}
