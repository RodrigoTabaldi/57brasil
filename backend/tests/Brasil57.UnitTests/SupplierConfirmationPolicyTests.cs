using Brasil57.Domain;
using Xunit;
namespace Brasil57.UnitTests;
public class SupplierConfirmationPolicyTests
{
    [Theory]
    [InlineData(SupplierStatus.NotRequested, SupplierStatus.Pending, true)]
    [InlineData(SupplierStatus.NotRequested, SupplierStatus.Confirmed, false)]
    [InlineData(SupplierStatus.Pending, SupplierStatus.Confirmed, true)]
    [InlineData(SupplierStatus.Pending, SupplierStatus.Unavailable, true)]
    [InlineData(SupplierStatus.Pending, SupplierStatus.Pending, false)]
    [InlineData(SupplierStatus.Unavailable, SupplierStatus.Confirmed, false)]
    [InlineData(SupplierStatus.Unavailable, SupplierStatus.Pending, true)]
    [InlineData(SupplierStatus.Confirmed, SupplierStatus.Pending, true)]
    public void Only_valid_transitions_are_allowed(SupplierStatus current, SupplierStatus next, bool expected) => Assert.Equal(expected, SupplierConfirmationPolicy.CanTransition(current, next));
}
