namespace SeminarDemo.Optimization
{
    public interface IPoolableProp
    {
        void OnSpawnedFromPool();
        void OnReturnedToPool();
    }
}
