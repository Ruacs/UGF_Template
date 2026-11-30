namespace Lokas
{
    public interface IRedDotRule
    {
        string Path { get; }
        int EvaluateCount();
    }
}
