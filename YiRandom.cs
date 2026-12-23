namespace NineSolsMemoryPractice
{
    /// <summary>
    /// Random numbers for Yi's fight. UnityEngine.Random is reseeded to 0 by the game on every scene load
    /// (GameCore.InitializeGameLevel), so draws made at the same point after a load come out the same each
    /// time; this generator is seeded once from the clock and is never reset by the game.
    /// </summary>
    internal static class YiRandom
    {
        private static readonly System.Random Rng = new System.Random();

        /// <summary>A float in [0, 1], as UnityEngine.Random.value.</summary>
        internal static float Value => (float)Rng.NextDouble();

        /// <summary>A float in [min, max], as UnityEngine.Random.Range(float, float).</summary>
        internal static float Range(float min, float max) => min + (max - min) * Value;

        /// <summary>An int in [min, max), as UnityEngine.Random.Range(int, int); min when max is not above it.</summary>
        internal static int Range(int min, int max) => max > min ? Rng.Next(min, max) : min;
    }
}
