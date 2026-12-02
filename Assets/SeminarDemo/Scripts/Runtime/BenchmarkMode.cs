namespace SeminarDemo.Optimization
{
    public enum BenchmarkMode
    {
        NaiveUnoptimized = 0,
        Step1_PoolAndZeroGc = 1,
        Step2_FullyOptimized = 2
    }

    public readonly struct BenchmarkSnapshot
    {
        public BenchmarkMode Mode { get; }
        public int Fps { get; }
        public float FrameTimeMs { get; }
        public int ActiveCount { get; }
        public int PooledIdleCount { get; }
        public int Score { get; }

        public BenchmarkSnapshot(
            BenchmarkMode mode,
            int fps,
            float frameTimeMs,
            int activeCount,
            int pooledIdleCount,
            int score)
        {
            Mode = mode;
            Fps = fps;
            FrameTimeMs = frameTimeMs;
            ActiveCount = activeCount;
            PooledIdleCount = pooledIdleCount;
            Score = score;
        }
    }
}
