namespace AutoUndercut.Core;

/// <summary>
/// Keeps a late answer to the previous search out of the next one. The game numbers its market
/// requests and starts over after a while, so only the last number is remembered.
/// </summary>
public sealed class AnswerFilter
{
    private int? current;
    private int? previous;

    /// <summary>False for more of the answer to the search before this one.</summary>
    public bool Accept(int requestId)
    {
        if (requestId == previous)
            return false;

        current = requestId;
        return true;
    }

    /// <summary>The search is over: whatever still arrives for it is late.</summary>
    public void Close()
    {
        if (current is null)
            return;

        previous = current;
        current = null;
    }
}
