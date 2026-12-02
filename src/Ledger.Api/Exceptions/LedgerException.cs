namespace Ledger.Api.Exceptions;

public class LedgerException : Exception
{
    public int StatusCode { get; }

    public LedgerException(string message, int statusCode = StatusCodes.Status400BadRequest)
        : base(message)
    {
        StatusCode = statusCode;
    }
}

public class NotFoundException : LedgerException
{
    public NotFoundException(string message)
        : base(message, StatusCodes.Status404NotFound)
    {
    }
}

public class ConflictException : LedgerException
{
    public ConflictException(string message)
        : base(message, StatusCodes.Status409Conflict)
    {
    }
}

public class InsufficientBalanceException : LedgerException
{
    public InsufficientBalanceException(string message)
        : base(message, StatusCodes.Status422UnprocessableEntity)
    {
    }
}
