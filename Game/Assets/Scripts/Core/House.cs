using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// The size of the house. GameTools/build_house.py draws the plan at 14 x 10 m and spreads it out by Scale (rooms,
    /// walls, doorways, where the furniture stands; heights stay). Places written in the original plan go through P.
    /// </summary>
    internal static class House
    {
        public const float Scale = 1.25f;
        /// <summary>Outer walls' centre lines: x 0..Width, z 0..Depth.</summary>
        public const float Width = 14f * Scale, Depth = 10f * Scale;

        /// <summary>A point given in the original 14 x 10 plan (x, z), in the house as it is built.</summary>
        public static Vector3 P(float x, float y, float z) => new Vector3(x * Scale, y, z * Scale);
    }
}
