namespace AtomikSocialFlow.Domain.Tests;

public sealed class ResultTests
{
    [Fact]
    public void Success_NoValue_IsSuccessTrue()
    {
        var result = Result.Success();

        result.IsSuccess.ShouldBeTrue();
        result.IsFailure.ShouldBeFalse();
    }

    [Fact]
    public void Failure_NoValue_CarriesError()
    {
        var error = new Error("Code.One", "Something went wrong.");

        var result = Result.Failure(error);

        result.IsSuccess.ShouldBeFalse();
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(error);
    }

    [Fact]
    public void Failure_ImplicitFromError_CreatesFailure()
    {
        Result result = new Error("Code.Two", "Bad thing.");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Code.Two");
    }

    [Fact]
    public void GenericSuccess_Value_IsAccessible()
    {
        var result = Result<int>.Success(42);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(42);
    }

    [Fact]
    public void GenericFailure_AccessingValue_Throws()
    {
        var result = Result<int>.Failure(new Error("Code.Three", "Nope."));

        Should.Throw<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void GenericResult_ImplicitFromValue_CreatesSuccess()
    {
        Result<string> result = "hello";

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe("hello");
    }

    [Fact]
    public void GenericResult_ImplicitFromError_CreatesFailure()
    {
        Result<string> result = new Error("Code.Four", "Bad.");

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Map_OnSuccess_TransformsValue()
    {
        var result = Result<int>.Success(2).Map(x => x * 2);

        result.Value.ShouldBe(4);
    }

    [Fact]
    public void Map_OnFailure_PropagatesError()
    {
        var error = new Error("Code.Five", "Failed.");
        var result = Result<int>.Failure(error).Map(x => x * 2);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(error);
    }

    [Fact]
    public void Bind_OnSuccess_ChainsResult()
    {
        var result = Result<int>.Success(2).Bind(x => Result<int>.Success(x + 1));

        result.Value.ShouldBe(3);
    }

    [Fact]
    public void Bind_OnFailure_PropagatesError()
    {
        var error = new Error("Code.Six", "Failed.");
        var result = Result<int>.Failure(error).Bind(x => Result<int>.Success(x + 1));

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(error);
    }

    [Fact]
    public void ToResult_FromGenericSuccess_IsSuccess()
    {
        var result = Result<int>.Success(1).ToResult();

        result.IsSuccess.ShouldBeTrue();
    }
}
