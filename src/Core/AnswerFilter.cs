namespace AutoUndercut.Core;

public sealed class AnswerFilter
{
    private int? current;
    private int? previous;

    public bool Accept(int requestId)
    {
        if (requestId == previous)
            return false;

        current = requestId;
        return true;
    }

    public void Close()
    {
        if (current is null)
            return;

        previous = current;
        current = null;
    }
}
