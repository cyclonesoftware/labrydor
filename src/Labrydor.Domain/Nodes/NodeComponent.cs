namespace Labrydor.Domain.Nodes;

[Flags]
public enum NodeComponent
{
    None = 0,
    LocalAgent = 1,
    LocalController = 2
}
