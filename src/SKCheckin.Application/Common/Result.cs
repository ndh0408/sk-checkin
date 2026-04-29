namespace SKCheckin.Application.Common;

public class Result
{
    public bool Success { get; set; }
    public string? Message { get; set; }
    public List<string>? Errors { get; set; }

    public static Result Ok(string? message = null) => new() { Success = true, Message = message };
    public static Result Fail(string message) => new() { Success = false, Message = message };
    public static Result Fail(List<string> errors) => new() { Success = false, Errors = errors, Message = errors.FirstOrDefault() };
}

public class Result<T> : Result
{
    public T? Data { get; set; }

    public static Result<T> Ok(T data, string? message = null) => new() { Success = true, Data = data, Message = message };
    public static Result<T> Fail(T? data, string message) => new() { Success = false, Data = data, Message = message };
    public new static Result<T> Fail(string message) => new() { Success = false, Message = message };
    public new static Result<T> Fail(List<string> errors) => new() { Success = false, Errors = errors, Message = errors.FirstOrDefault() };
}

public class PagedResult<T> : Result<IEnumerable<T>>
{
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;

    public static PagedResult<T> Ok(IEnumerable<T> data, int totalCount, int page, int pageSize)
        => new() { Success = true, Data = data, TotalCount = totalCount, Page = page, PageSize = pageSize };
}
