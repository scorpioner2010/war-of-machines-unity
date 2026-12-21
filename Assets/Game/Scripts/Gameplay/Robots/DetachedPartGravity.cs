using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    // Detached parts can outlive the vehicle. Double the acceleration for double the fall height.
    [DisallowMultipleComponent]
    public sealed class DetachedPartGravity : MonoBehaviour
    {
        private Rigidbody _body;

        public static void Release(Rigidbody body)
        {
            body.isKinematic = false;
            if (!body.TryGetComponent(out DetachedPartGravity gravity))
                gravity = body.gameObject.AddComponent<DetachedPartGravity>();
            gravity._body = body;
        }

        private void FixedUpdate()
        {
            if (_body && !_body.isKinematic && _body.useGravity && !_body.IsSleeping())
                _body.AddForce(Physics.gravity, ForceMode.Acceleration);
        }
    }
}
