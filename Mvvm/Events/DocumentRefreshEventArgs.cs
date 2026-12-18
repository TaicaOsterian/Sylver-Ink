namespace SylverInk.Mvvm.Events;

internal sealed class DocumentRefreshEventArgs(IEnumerable<Block> blocks) : EventArgs
{
    public IEnumerable<Block> NewBlocks { get; } = blocks;
}
