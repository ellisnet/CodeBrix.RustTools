using System;
using SilverAssertions;
using Xunit;

namespace CodeBrix.RustTools.Tests;

public class VendorVerificationExceptionTests
{
    [Fact]
    public void message_only_constructor_uses_the_message_as_the_summary()
    {
        //Act
        var exception = new VendorVerificationException("vendor folder changed");

        //Assert
        exception.Message.Should().Be("vendor folder changed");
        exception.Summary.Should().Be("vendor folder changed");
        exception.Report.Should().BeNull();
        exception.Should().BeAssignableTo<RustToolsException>();
    }

    [Fact]
    public void inner_exception_constructor_keeps_the_cause()
    {
        //Arrange
        var cause = new InvalidOperationException("io");

        //Act
        var exception = new VendorVerificationException("failed", cause);

        //Assert
        exception.InnerException.Should().BeSameAs(cause);
        exception.Summary.Should().Be("failed");
    }
}
