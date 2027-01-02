using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    // A single bounded emitter per mark renderer. World simulation leaves the cloud at contact.
    internal sealed class GroundDust
    {
        private ParticleSystem _dust;
        private float _next;

        internal void Kick(Transform owner, Vector3 at, Vector3 normal, float width, bool step)
        {
#if !UNITY_SERVER
            if (Time.time < _next || !owner.gameObject.activeInHierarchy) return;
            Camera camera = Camera.main;
            if (!camera || (camera.transform.position - at).sqrMagnitude > 100f * 100f) return;
            if (!_dust)
            {
                var prefab = Resources.Load<ParticleSystem>("RAVGroundPuff");
                if (!prefab) return;
                _dust = Object.Instantiate(prefab,owner,false);
            }

            _next = Time.time + (step ? .035f : .055f);
            var emit = new ParticleSystem.EmitParams
            {
                position = at + normal * .04f,
                velocity = normal * (step ? .66f : .38f),
                startSize = Mathf.Clamp(width,.32f,1.4f) * (step ? .61f : .46f),
                applyShapeToPosition = false
            };
            _dust.Emit(emit, step ? 6 : 3);
#endif
        }

        internal void Clear()
        {
            if (_dust) _dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            _next = 0;
        }
    }
}
