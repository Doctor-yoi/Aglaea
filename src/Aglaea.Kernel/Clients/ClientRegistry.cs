using Aglaea.Kernel.Data;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aglaea.Kernel.Clients;

/// <summary>
/// 客户端登记表，供客户端绑定调用。
/// </summary>
public sealed partial class ClientRegistry(
    AglaeaDbContext db,
    EnrollmentCodeService enrollmentCodes,
    ClientSessionTracker sessions,
    IClientEventPublisher events,
    IOptions<ClientRegistryOptions> options,
    TimeProvider time,
    ILogger<ClientRegistry> logger) : IClientRegistry
{
    private const int MaxIpLength = 64;
    private const int MaxVersionLength = 64;
    private const int MaxComputerNameLength = 128;
    private const int MaxCapabilityLength = 256;
    private const int MaxCapabilities = 512;

    /// <inheritdoc />
    public async Task<ClientRegistrationResult> RegisterAsync(ClientRegistrationRequest request,
        CancellationToken cancellationToken = default)
    {
        var bindingId = ValidateBindingId(request.BindingId);
        if (request.Cuid == Guid.Empty)
        {
            throw new DomainException(DomainErrorKind.Invalid, "client_cuid_invalid", "客户端 ID 无效。");
        }

        var now = time.GetUtcNow();
        var client = await db.Clients.FirstOrDefaultAsync(c => c.Cuid == request.Cuid, cancellationToken);
        if (client == null)
        {
            try
            {
                client = await RegisterNewAsync(request, bindingId, now, cancellationToken);
                events.Publish(ToEvent(ClientEventKind.Registered, client));
                return new ClientRegistrationResult(client.Id, client.ApprovalState, true);
            }
            catch (DbUpdateException e) when (e.IsUniqueViolation())
            {
                // 同一个客户端并发注册，另一个请求已经创建了记录，按已注册的客户端处理。
                db.ChangeTracker.Clear();
                client = await db.Clients.FirstAsync(c => c.Cuid == request.Cuid, cancellationToken);
            }
        }

        client.BindingId = bindingId;
        client.LastIp = Truncate(request.RemoteIp, MaxIpLength) ?? client.LastIp;
        client.LastSeenAt = now;
        if (request.Info != null)
        {
            ApplyInfo(client, request.Info);
        }

        if (request.Capabilities != null)
        {
            client.Capabilities = NormalizeCapabilities(request.Capabilities);
        }

        await db.SaveChangesAsync(cancellationToken);
        events.Publish(ToEvent(ClientEventKind.Updated, client));
        return new ClientRegistrationResult(client.Id, client.ApprovalState, false);
    }

    private Task<Client> RegisterNewAsync(ClientRegistrationRequest request, string bindingId, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        db.InTransactionAsync(null, async () =>
        {
            var settings = options.Value;
            Guid orgNodeId;
            Guid? codeId = null;
            ClientApprovalState approvalState;
            if (!string.IsNullOrWhiteSpace(request.EnrollmentCode))
            {
                var enrollment = await enrollmentCodes.RedeemAsync(request.EnrollmentCode, cancellationToken);
                orgNodeId = enrollment.OrgNodeId;
                codeId = enrollment.CodeId;
                approvalState = enrollment.RequiresApproval ? ClientApprovalState.Pending : ClientApprovalState.Approved;
            }
            else if (settings.AllowRegistrationWithoutCode)
            {
                orgNodeId = OrgNode.RootId;
                approvalState = settings.AutoApproveWithoutCode
                    ? ClientApprovalState.Approved
                    : ClientApprovalState.Pending;
            }
            else
            {
                throw new DomainException(DomainErrorKind.Invalid, "enrollment_code_required", "服务器要求使用注册码加入。");
            }

            var client = new Client
            {
                Id = Guid.CreateVersion7(),
                Cuid = request.Cuid,
                BindingId = bindingId,
                OrgNodeId = orgNodeId,
                ApprovalState = approvalState,
                EnrollmentCodeId = codeId,
                RegisteredAt = now,
                LastSeenAt = now,
                LastIp = Truncate(request.RemoteIp, MaxIpLength),
                Capabilities = NormalizeCapabilities(request.Capabilities ?? []),
            };
            if (request.Info != null)
            {
                ApplyInfo(client, request.Info);
            }

            db.Clients.Add(client);
            await db.SaveChangesAsync(cancellationToken);
            return client;
        }, cancellationToken);

    /// <inheritdoc />
    public async Task UnregisterAsync(Guid cuid, CancellationToken cancellationToken = default)
    {
        var client = await db.Clients.FirstOrDefaultAsync(c => c.Cuid == cuid, cancellationToken);
        if (client == null)
        {
            return;
        }

        db.Clients.Remove(client);
        await db.SaveChangesAsync(cancellationToken);
        if (sessions.CloseByCuid(cuid) is { } session)
        {
            events.Publish(ToEvent(ClientEventKind.Offline, client, session.SessionId));
        }

        events.Publish(ToEvent(ClientEventKind.Removed, client));
    }

    /// <inheritdoc />
    public async Task<ClientSessionHandle> OpenSessionAsync(string bindingId, Guid cuid, string? remoteIp,
        CancellationToken cancellationToken = default)
    {
        bindingId = ValidateBindingId(bindingId);
        var client = await db.Clients.FirstOrDefaultAsync(c => c.Cuid == cuid, cancellationToken)
                     ?? throw new DomainException(DomainErrorKind.NotFound, "client_not_registered", "客户端尚未注册。");
        switch (client.ApprovalState)
        {
            case ClientApprovalState.Pending:
                throw new DomainException(DomainErrorKind.Forbidden, "client_pending_approval", "客户端正在等待管理员审批。");
            case ClientApprovalState.Rejected:
                throw new DomainException(DomainErrorKind.Forbidden, "client_rejected", "客户端已被管理员拒绝。");
        }

        client.BindingId = bindingId;
        client.LastIp = Truncate(remoteIp, MaxIpLength) ?? client.LastIp;
        client.LastSeenAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);

        var session = sessions.Open(client.Id, cuid, client.OrgNodeId, bindingId, client.LastIp, out var replaced);
        if (replaced != null)
        {
            LogSessionReplaced(cuid, replaced.SessionId);
            events.Publish(ToEvent(ClientEventKind.Offline, client, replaced.SessionId));
        }

        LogSessionOpened(cuid, bindingId, client.LastIp, session.SessionId);

        events.Publish(ToEvent(ClientEventKind.Online, client, session.SessionId));
        return new ClientSessionHandle(session.SessionId, client.Id, cuid);
    }

    /// <inheritdoc />
    public bool Heartbeat(Guid sessionId) => sessions.Heartbeat(sessionId);

    /// <inheritdoc />
    public async Task CloseSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (sessions.Close(sessionId) is { } session)
        {
            LogSessionClosed(session.Cuid, session.SessionId);
            await OnSessionsClosedAsync([session], cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task UpdateInfoAsync(Guid cuid, ClientInfo info, CancellationToken cancellationToken = default)
    {
        var client = await FindAsync(cuid, cancellationToken);
        ApplyInfo(client, info);
        await db.SaveChangesAsync(cancellationToken);
        events.Publish(ToEvent(ClientEventKind.Updated, client));
    }

    /// <inheritdoc />
    public async Task UpdateCapabilitiesAsync(Guid cuid, IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default)
    {
        var client = await FindAsync(cuid, cancellationToken);
        var normalized = NormalizeCapabilities(capabilities);
        if (normalized.SequenceEqual(client.Capabilities))
        {
            return;
        }

        client.Capabilities = normalized;
        await db.SaveChangesAsync(cancellationToken);
        events.Publish(ToEvent(ClientEventKind.Updated, client));
    }

    /// <inheritdoc />
    public bool IsOnline(Guid cuid) => sessions.IsOnline(cuid);

    /// <summary>
    /// 关闭全部心跳超时的会话。由后台任务定期调用。
    /// </summary>
    /// <returns>被关闭的会话数量。</returns>
    public async Task<int> CloseExpiredSessionsAsync(CancellationToken cancellationToken = default)
    {
        var expired = sessions.CloseExpired();
        foreach (var session in expired)
        {
            LogSessionExpired(session.Cuid, session.SessionId, session.LastHeartbeat);
        }

        if (expired.Count > 0)
        {
            await OnSessionsClosedAsync(expired, cancellationToken);
        }

        return expired.Count;
    }

    /// <summary>
    /// 将在线客户端的最近心跳时间写入数据库。由后台任务定期调用。
    /// </summary>
    public Task FlushLastSeenAsync(CancellationToken cancellationToken = default) =>
        UpdateLastSeenAsync(sessions.GetAll(), cancellationToken);

    private async Task OnSessionsClosedAsync(IReadOnlyCollection<ClientSession> closed,
        CancellationToken cancellationToken)
    {
        await UpdateLastSeenAsync(closed, cancellationToken);
        foreach (var session in closed)
        {
            events.Publish(new ClientEvent(ClientEventKind.Offline, session.ClientId, session.Cuid, session.OrgNodeId,
                session.SessionId));
        }
    }

    private async Task UpdateLastSeenAsync(IReadOnlyCollection<ClientSession> sessionList,
        CancellationToken cancellationToken)
    {
        if (sessionList.Count == 0)
        {
            return;
        }

        var ids = sessionList.Select(s => s.ClientId).ToArray();
        var seen = sessionList.Select(s => s.LastHeartbeat).ToArray();
        await db.Database.ExecuteSqlAsync($"""
            UPDATE "Clients" AS c SET "LastSeenAt" = v.seen
            FROM unnest({ids}, {seen}) AS v(id, seen)
            WHERE c."Id" = v.id AND (c."LastSeenAt" IS NULL OR c."LastSeenAt" < v.seen)
            """, cancellationToken);
    }

    private async Task<Client> FindAsync(Guid cuid, CancellationToken cancellationToken) =>
        await db.Clients.FirstOrDefaultAsync(c => c.Cuid == cuid, cancellationToken)
        ?? throw new DomainException(DomainErrorKind.NotFound, "client_not_registered", "客户端尚未注册。");

    internal static ClientEvent ToEvent(ClientEventKind kind, Client client, Guid? sessionId = null,
        Guid? mergedIntoClientId = null) =>
        new(kind, client.Id, client.Cuid, client.OrgNodeId, sessionId, mergedIntoClientId);

    private static void ApplyInfo(Client client, ClientInfo info)
    {
        client.Info = info;
        client.ClientVersion = Truncate(info.ClientVersion, MaxVersionLength);
        client.ComputerName = Truncate(info.ComputerName, MaxComputerNameLength);
        client.HardwareFingerprint = HardwareFingerprint.Compute(info);
    }

    /// <summary>
    /// 规范化能力列表：去掉空白与重复项并按序数排序。
    /// </summary>
    internal static List<string> NormalizeCapabilities(IEnumerable<string> capabilities)
    {
        var result = capabilities
            .Select(c => c.Trim())
            .Where(c => c.Length is > 0 and <= MaxCapabilityLength)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (result.Count > MaxCapabilities)
        {
            throw new DomainException(DomainErrorKind.Invalid, "client_capabilities_too_many", "客户端上报的能力过多。");
        }

        return result;
    }

    private static string ValidateBindingId(string bindingId)
    {
        bindingId = bindingId.Trim();
        if (bindingId.Length is 0 or > Client.MaxBindingIdLength)
        {
            throw new DomainException(DomainErrorKind.Invalid, "client_binding_invalid", "绑定 ID 无效。");
        }

        return bindingId;
    }

    private static string? Truncate(string? value, int maxLength)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }

    [LoggerMessage(LogLevel.Information, "客户端 {Cuid} 已上线（绑定 {BindingId}，IP {RemoteIp}，会话 {SessionId}）。")]
    private partial void LogSessionOpened(Guid cuid, string bindingId, string? remoteIp, Guid sessionId);

    [LoggerMessage(LogLevel.Information, "客户端 {Cuid} 已离线：连接已断开（会话 {SessionId}）。")]
    private partial void LogSessionClosed(Guid cuid, Guid sessionId);

    [LoggerMessage(LogLevel.Warning, "客户端 {Cuid} 已离线：超过心跳超时时间没有收到心跳，最近一次心跳 {LastHeartbeat:u}（会话 {SessionId}）。")]
    private partial void LogSessionExpired(Guid cuid, Guid sessionId, DateTimeOffset lastHeartbeat);

    [LoggerMessage(LogLevel.Information, "客户端 {Cuid} 建立了新会话，旧会话 {SessionId} 已关闭。")]
    private partial void LogSessionReplaced(Guid cuid, Guid sessionId);
}
