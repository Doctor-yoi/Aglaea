using Aglaea.PluginSdk;
using Aglaea.Kernel.Data;
using Aglaea.Kernel.Organization;
using Aglaea.Testing;

namespace Aglaea.Kernel.Tests.Organization;

public sealed class EnrollmentCodeServiceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly TestTimeProvider _time = new();
    private readonly List<AglaeaDbContext> _contexts = [];
    private Func<AglaeaDbContext> _createDb = null!;
    private Guid _classId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _createDb = await postgres.CreateKernelDatabaseAsync();
        var org = new OrgService(NewDb(), _time);
        _classId = (await org.CreateAsync(OrgNode.RootId, "1班", OrgNodeKinds.Class, cancellationToken: Ct)).Id;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var db in _contexts)
        {
            await db.DisposeAsync();
        }
    }

    private AglaeaDbContext NewDb()
    {
        var db = _createDb();
        _contexts.Add(db);
        return db;
    }

    private EnrollmentCodeService NewService() => new(NewDb(), _time);

    [Theory]
    [InlineData("ABCD-EFGH", "ABCDEFGH")]
    [InlineData(" abcd efgh ", "ABCDEFGH")]
    [InlineData("23456789", "23456789")]
    [InlineData("ABCD-EFG", null)]
    [InlineData("ABCD-EFG0", null)]
    [InlineData("ABCD-EFGI", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NormalizesUserInput(string? input, string? expected) =>
        Assert.Equal(expected, EnrollmentCodeFormat.Normalize(input));

    [Fact]
    public void GeneratesFormattableCodes()
    {
        var code = EnrollmentCodeFormat.Generate();

        Assert.Equal(code, EnrollmentCodeFormat.Normalize(code));
        Assert.Matches("^[2-9A-Z]{4}-[2-9A-Z]{4}$", EnrollmentCodeFormat.Format(code));
    }

    [Fact]
    public async Task RedeemsCodeAndCountsUses()
    {
        var code = await NewService().CreateAsync(_classId, requiresApproval: true, note: " 机房 ",
            cancellationToken: Ct);
        Assert.Equal("机房", code.Note);

        var result = await NewService().RedeemAsync(EnrollmentCodeFormat.Format(code.Code).ToLowerInvariant(), Ct);

        Assert.Equal(new EnrollmentResult(code.Id, _classId, true), result);
        Assert.Equal(1, (await NewService().GetAsync(code.Id, Ct)).UsedCount);
        Assert.Single(await NewService().ListAsync(_classId, Ct));
    }

    [Fact]
    public async Task ConcurrentRedemptionsNeverExceedMaxUses()
    {
        var code = await NewService().CreateAsync(_classId, false, maxUses: 3, cancellationToken: Ct);

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(async _ =>
        {
            try
            {
                await NewService().RedeemAsync(code.Code, Ct);
                return true;
            }
            catch (DomainException)
            {
                return false;
            }
        }));

        Assert.Equal(3, results.Count(r => r));
        var stored = await NewService().GetAsync(code.Id, Ct);
        Assert.Equal(3, stored.UsedCount);
        Assert.False(stored.IsUsableAt(_time.Now));
    }

    [Fact]
    public async Task ExpiredRevokedAndUnknownCodesAreRejectedAlike()
    {
        var expiring = await NewService().CreateAsync(_classId, false, expiresAt: _time.Now.AddHours(1),
            cancellationToken: Ct);
        var revoked = await NewService().CreateAsync(_classId, false, cancellationToken: Ct);
        await NewService().RevokeAsync(revoked.Id, Ct);

        await NewService().RedeemAsync(expiring.Code, Ct);
        _time.Advance(TimeSpan.FromHours(1));

        await AssertInvalidCodeAsync(expiring.Code);
        await AssertInvalidCodeAsync(revoked.Code);
        await AssertInvalidCodeAsync("ZZZZ-ZZZZ");
        await AssertInvalidCodeAsync("not a code");
    }

    [Fact]
    public async Task ValidatesCreationParameters()
    {
        await AssertErrorAsync("enrollment_code_expiry_invalid",
            () => NewService().CreateAsync(_classId, false, expiresAt: _time.Now, cancellationToken: Ct));
        await AssertErrorAsync("enrollment_code_max_uses_invalid",
            () => NewService().CreateAsync(_classId, false, maxUses: 0, cancellationToken: Ct));
        await AssertErrorAsync("enrollment_code_note_invalid",
            () => NewService().CreateAsync(_classId, false, note: new string('a', 201), cancellationToken: Ct));
        await AssertErrorAsync("org_node_not_found",
            () => NewService().CreateAsync(Guid.NewGuid(), false, cancellationToken: Ct));
        await AssertErrorAsync("enrollment_code_not_found", () => NewService().RevokeAsync(Guid.NewGuid(), Ct));
    }

    private async Task AssertInvalidCodeAsync(string code) =>
        await AssertErrorAsync("enrollment_code_invalid", () => NewService().RedeemAsync(code, Ct));

    private static async Task AssertErrorAsync(string code, Func<Task> action)
    {
        var exception = await Assert.ThrowsAnyAsync<DomainException>(action);
        Assert.Equal(code, exception.Code);
    }
}
