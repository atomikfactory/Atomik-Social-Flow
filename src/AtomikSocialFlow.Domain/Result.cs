using System.Globalization;

namespace AtomikSocialFlow.Domain;

// CA1716: "Error" is the contractual name for this type per docs/plan/03-domain-and-interfaces.md
// (Result<T> with Error(Code, Message)); renaming it would break the documented contract.
#pragma warning disable CA1716

/// <summary>A machine-readable code and human-readable message describing a business failure.</summary>
public readonly record struct Error(string Code, string Message)
{
    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Code}: {Message}");
}

#pragma warning restore CA1716

/// <summary>The outcome of an operation that can fail, without a return value.</summary>
public readonly struct Result : IEquatable<Result>
{
    private Result(bool isSuccess, Error error)
    {
        IsSuccess = isSuccess;
        Error = error;
    }

    /// <summary>True when the operation succeeded.</summary>
    public bool IsSuccess { get; }

    /// <summary>True when the operation failed.</summary>
    public bool IsFailure => !IsSuccess;

    /// <summary>The failure detail. Default when <see cref="IsSuccess" /> is true.</summary>
    public Error Error { get; }

    /// <summary>Creates a successful result.</summary>
    public static Result Success() => new(true, default);

    /// <summary>Creates a failed result carrying <paramref name="error" />.</summary>
    public static Result Failure(Error error) => new(false, error);

    /// <summary>Creates a failed result from a code and message.</summary>
    public static Result Failure(string code, string message) => Failure(new Error(code, message));

    /// <summary>Implicitly wraps an <see cref="Error" /> as a failed result.</summary>
    public static implicit operator Result(Error error) => Failure(error);

    /// <inheritdoc />
    public bool Equals(Result other) => IsSuccess == other.IsSuccess && Error.Equals(other.Error);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Result other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(IsSuccess, Error);

    /// <summary>Equality operator.</summary>
    public static bool operator ==(Result left, Result right) => left.Equals(right);

    /// <summary>Inequality operator.</summary>
    public static bool operator !=(Result left, Result right) => !left.Equals(right);
}

// CA1000 (no static members on generic types): Success/Failure factories on Result<T> are the
// idiomatic construction surface for this type (mirrors Task.FromResult-style helpers) and are
// used throughout Domain/Application/tests; splitting them onto a non-generic helper would hide
// the value type behind a second name for no readability gain.
#pragma warning disable CA1000

/// <summary>The outcome of an operation that can fail, carrying a value of type <typeparamref name="T" /> on success.</summary>
public readonly struct Result<T> : IEquatable<Result<T>>
{
    private readonly T? _value;

    private Result(bool isSuccess, T? value, Error error)
    {
        IsSuccess = isSuccess;
        _value = value;
        Error = error;
    }

    /// <summary>True when the operation succeeded.</summary>
    public bool IsSuccess { get; }

    /// <summary>True when the operation failed.</summary>
    public bool IsFailure => !IsSuccess;

    /// <summary>The failure detail. Default when <see cref="IsSuccess" /> is true.</summary>
    public Error Error { get; }

    /// <summary>The success value. Throws <see cref="InvalidOperationException" /> when <see cref="IsFailure" />.</summary>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException(
            string.Create(CultureInfo.InvariantCulture, $"Cannot access Value of a failed result: {Error}."));

    /// <summary>Creates a successful result carrying <paramref name="value" />.</summary>
    public static Result<T> Success(T value) => new(true, value, default);

    /// <summary>Creates a failed result carrying <paramref name="error" />.</summary>
    public static Result<T> Failure(Error error) => new(false, default, error);

    /// <summary>Implicitly wraps a value as a successful result.</summary>
    public static implicit operator Result<T>(T value) => Success(value);

    /// <summary>Implicitly wraps an <see cref="Error" /> as a failed result.</summary>
    public static implicit operator Result<T>(Error error) => Failure(error);

    /// <summary>Projects the success value; propagates failure unchanged.</summary>
    public Result<TOut> Map<TOut>(Func<T, TOut> map) =>
        IsSuccess ? Result<TOut>.Success(map(Value)) : Result<TOut>.Failure(Error);

    /// <summary>Chains another fallible operation; propagates failure unchanged.</summary>
    public Result<TOut> Bind<TOut>(Func<T, Result<TOut>> bind) =>
        IsSuccess ? bind(Value) : Result<TOut>.Failure(Error);

    /// <summary>Converts to a non-generic <see cref="Result" />, discarding the value on success.</summary>
    public Result ToResult() => IsSuccess ? Result.Success() : Result.Failure(Error);

    /// <inheritdoc />
    public bool Equals(Result<T> other) =>
        IsSuccess == other.IsSuccess
        && Error.Equals(other.Error)
        && EqualityComparer<T?>.Default.Equals(_value, other._value);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Result<T> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(IsSuccess, Error, _value);

    /// <summary>Equality operator.</summary>
    public static bool operator ==(Result<T> left, Result<T> right) => left.Equals(right);

    /// <summary>Inequality operator.</summary>
    public static bool operator !=(Result<T> left, Result<T> right) => !left.Equals(right);
}

#pragma warning restore CA1000
