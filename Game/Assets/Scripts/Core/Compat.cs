using UnityEngine;

namespace JeongHouse
{
    /// <summary>The few engine calls that were renamed in Unity 6, so the project compiles on 2022.3 and 6.x alike.</summary>
    internal static class Compat
    {
        public static void SetVelocity(Rigidbody rb, Vector3 v)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = v;
#else
            rb.velocity = v;
#endif
        }

        public static void SetDamping(Rigidbody rb, float linear, float angular)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearDamping = linear;
            rb.angularDamping = angular;
#else
            rb.drag = linear;
            rb.angularDrag = angular;
#endif
        }

        public static T FindOne<T>() where T : Object => Object.FindFirstObjectByType<T>();

        public static T[] FindAll<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsSortMode.None);
    }
}
