using System.Buffers.Binary;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;

namespace Sensei.Host.Authentication;

// A Work step-up does not change login requirements or mint a second session.
public sealed class WorkAuthenticator(SenseiDbContext db, IDataProtectionProvider keys)
{
    internal static readonly object RequiredKey = new();
    internal const string Provider = "Sensei.WorkAuthenticator.v1";
    internal const string Session = "sensei:session-id", Factor = "sensei:factor-id", Verified = "sensei:factor-time";
    private const string Active = "active", Pending = "pending";
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private record State(string Id, string Secret, long Counter, string[] Recovery);
    private record Setup(string Token, string Session, string Secret, long Expires);
    public record Proof(string? Code, string? Method);
    public record Confirmation(string? SetupToken, string? Code);
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private IQueryable<IdentityUserToken<Guid>> Row(Guid id, string name) => db.Set<IdentityUserToken<Guid>>()
        .Where(x => x.UserId == id && x.LoginProvider == Provider && x.Name == name);
    private IDataProtector Protector(Guid id, string name) => keys.CreateProtector(Provider, id.ToString("N"), name);
    private T Open<T>(Guid id, string name, string value) => JsonSerializer.Deserialize<T>(Protector(id,name).Unprotect(value))!;
    private async Task<T?> Read<T>(Guid id,string name,CancellationToken ct) where T:class
    {
        var value = await Row(id,name).AsNoTracking().Select(x=>x.Value).SingleOrDefaultAsync(ct);
        return value is null ? null : Open<T>(id,name,value);
    }
    private async Task Write<T>(Guid id,string name,T data,CancellationToken ct)
    {
        var row = await Row(id,name).SingleOrDefaultAsync(ct);
        if(row is null) { row=new(){UserId=id,LoginProvider=Provider,Name=name}; db.Add(row); }
        row.Value=Protector(id,name).Protect(JsonSerializer.Serialize(data));
        await db.SaveChangesAsync(ct);
    }
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> Lock(Guid id,CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(ct);
        try { await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({Provider+id.ToString("N")}, 0))", ct); return tx; }
        catch { await tx.DisposeAsync(); throw; }
    }
    public async Task<(bool Enabled,bool Fresh)> Status(ClaimsPrincipal user,CancellationToken ct)
    {
        var recent = ExternalAuthenticationEndpoints.IsRecent(user);
        if(!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier),out var id)) return(false,recent);
        var state=await Read<State>(id,Active,ct);
        if(state is null) return(false,recent);
        return(true,user.HasClaim(Factor,state.Id) && user.HasClaim(x=>x.Type==Session) &&
            long.TryParse(user.FindFirstValue(Verified),NumberStyles.None,CultureInfo.InvariantCulture,out var time) && Now-time is >= 0 and <= 300);
    }
    internal static async Task<bool> IsRecent(HttpContext c) =>
        (await c.RequestServices.GetRequiredService<WorkAuthenticator>().Status(c.User,c.RequestAborted)).Fresh;

    internal static async Task<bool> Authorize(HttpContext c, bool requireWhenUnenrolled)
    {
        var (enabled, fresh) = await c.RequestServices.GetRequiredService<WorkAuthenticator>().Status(c.User,c.RequestAborted);
        if (enabled && !fresh) c.Items[RequiredKey] = true;
        return fresh || (!enabled && !requireWhenUnenrolled);
    }

    private static async Task Renew(HttpContext c,string sid,State? state)
    {
        var ticket=await c.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!ticket.Succeeded || ticket.Principal?.Identity is not ClaimsIdentity original) throw new UnauthorizedAccessException();
        var identity=new ClaimsIdentity(original);
        foreach(var claim in identity.Claims.Where(x=>x.Type is Session or Factor or Verified).ToArray()) identity.RemoveClaim(claim);
        identity.AddClaim(new Claim(Session,sid));
        if(state is not null) { identity.AddClaim(new Claim(Factor,state.Id)); identity.AddClaim(new Claim(Verified,Now.ToString(CultureInfo.InvariantCulture))); }
        await c.SignInAsync(IdentityConstants.ApplicationScheme,new ClaimsPrincipal(identity),ticket.Properties);
    }
    private static string RandomToken()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private static string Digest(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(value)));
    internal static string Base32(byte[] bytes)
    {
        var output=new StringBuilder(); int buffer=0,bits=0;
        foreach(var b in bytes){buffer=(buffer<<8)|b; bits+=8;while(bits>=5){bits-=5;output.Append(Alphabet[(buffer>>bits)&31]);}}
        if(bits>0) output.Append(Alphabet[(buffer<<(5-bits))&31]);return output.ToString();
    }
    internal static long Match(string secret,string? code,long now,long last)
    {
        if(code is not {Length:6} || !code.All(char.IsAsciiDigit)) return -1;
        var key=Convert.FromBase64String(secret);
        var input=Encoding.ASCII.GetBytes(code);
        Span<byte> message=stackalloc byte[8]; long winner=-1;
        for(long step=now/30-1;step<=now/30+1;step++){
            BinaryPrimitives.WriteInt64BigEndian(message,step);
            var hash=HMACSHA1.HashData(key,message); int at=hash[^1]&15;
            var n=(BinaryPrimitives.ReadUInt32BigEndian(hash.AsSpan(at,4))&0x7fff_ffffu)%1000000;
            if(CryptographicOperations.FixedTimeEquals(input,Encoding.ASCII.GetBytes(n.ToString("D6",CultureInfo.InvariantCulture))) && step>last)winner=step;
        }
        CryptographicOperations.ZeroMemory(key);return winner;
    }
    private static string[] Codes()=>Enumerable.Range(0,8).Select(_=>Convert.ToHexString(RandomNumberGenerator.GetBytes(10))).ToArray();
    private static IResult Invalid(HttpContext c)=>HttpContract.Problem(c,"invalid_factor_proof",400,"The code is invalid, expired, or already used.");
    private static IResult Conflict(HttpContext c)=>HttpContract.Problem(c,"factor_state_changed",409,"Refresh the authenticator settings and try again.");

    public async Task<IResult> Start(HttpContext c,ReauthenticateRequest body,UserManager<LoginAccount> users,SignInManager<LoginAccount> signIn)
    {
        var ct=c.RequestAborted;var id=c.OwnerId();var account=await users.FindByIdAsync(id.ToString());
        if(account is null || string.IsNullOrEmpty(body.Password) || body.Password.Length>256 ||
           !(await signIn.CheckPasswordSignInAsync(account,body.Password,lockoutOnFailure:true)).Succeeded)
            return HttpContract.Problem(c,"reauthentication_failed",400,"Password confirmation failed.");
        await using var tx=await Lock(id,ct);
        if(await Row(id,Active).AnyAsync(ct))return Conflict(c);
        var sid=c.User.FindFirstValue(Session)??RandomToken();var token=RandomToken();var bytes=RandomNumberGenerator.GetBytes(20);
        await Write(id,Pending,new Setup(Digest(token),sid,Convert.ToBase64String(bytes),Now+300),ct);
        await tx.CommitAsync(ct); await Renew(c,sid,null);
        var secret=Base32(bytes);const string issuer="Sensei++";
        var uri="otpauth://totp/"+Uri.EscapeDataString(issuer)+":"+Uri.EscapeDataString(account.Email??id.ToString())+"?secret="+secret+"&issuer="+Uri.EscapeDataString(issuer)+"&algorithm=SHA1&digits=6&period=30";
        return Results.Ok(new{setupToken=token,secret,otpauthUri=uri});
    }
    public async Task<IResult> Confirm(HttpContext c,Confirmation body)
    {
        var id=c.OwnerId();var ct=c.RequestAborted;await using var tx=await Lock(id,ct);
        if(await Row(id,Active).AnyAsync(ct))return Conflict(c);
        var pending=await Read<Setup>(id,Pending,ct);
        if(pending is null || pending.Expires<=Now || pending.Session!=c.User.FindFirstValue(Session) ||
           body.SetupToken is not {Length:32} || Digest(body.SetupToken)!=pending.Token)return Invalid(c);
        var counter=Match(pending.Secret,body.Code,Now,-1); if(counter<0)return Invalid(c);
        var codes=Codes();var state=new State(RandomToken(),pending.Secret,counter,codes.Select(Digest).ToArray());
        await Write(id,Active,state,ct);await Row(id,Pending).ExecuteDeleteAsync(ct); await tx.CommitAsync(ct);
        await Renew(c,pending.Session,state);return Results.Ok(new{recoveryCodes=codes});
    }
    public async Task<IResult> Prove(HttpContext c,Proof body,string operation)
    {
        var id=c.OwnerId();var ct=c.RequestAborted;await using var tx=await Lock(id,ct);
        var state=await Read<State>(id,Active,ct); if(state is null)return Conflict(c);
        if(body.Method=="totp"){
            long counter=Match(state.Secret,body.Code,Now,state.Counter);if(counter<0)return Invalid(c);
            state=state with{Counter=counter};
        }else if(body.Method=="recovery" && body.Code is {Length:20} code && code.All(char.IsAsciiHexDigit)){
            var digest=Digest(code.ToUpperInvariant()); if(!state.Recovery.Contains(digest,StringComparer.Ordinal))return Invalid(c);
            state=state with{Recovery=state.Recovery.Where(x=>x!=digest).ToArray()};
        }else return Invalid(c);
        string[]? codes=null;
        if(operation=="disable") await Row(id,Active).ExecuteDeleteAsync(ct);
        else{
            if(operation=="rotate"){codes=Codes();state=state with{Id=RandomToken(),Recovery=codes.Select(Digest).ToArray()};}
            await Write(id,Active,state,ct);
        }
        await tx.CommitAsync(ct);
        await Renew(c,c.User.FindFirstValue(Session)??RandomToken(),operation=="disable"?null:state);
        return codes is null?Results.NoContent():Results.Ok(new{recoveryCodes=codes});
    }
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/auth/step-up").RequireAuthorization(p => p.AddAuthenticationSchemes(IdentityConstants.ApplicationScheme).RequireAuthenticatedUser()).WithMetadata(new WorkAccountEndpoint());
        g.MapGet("",async (HttpContext c,WorkAuthenticator s)=>{var (enabled,fresh)=await s.Status(c.User,c.RequestAborted);return Results.Ok(new{enabled,fresh});}).WithName("GetWorkAuthenticator");
        g.MapPost("/enroll",(HttpContext c,ReauthenticateRequest p,UserManager<LoginAccount> u,SignInManager<LoginAccount> m,WorkAuthenticator s)=>s.Start(c,p,u,m)).RequireRateLimiting("WorkFactorProof");
        g.MapPost("/enroll/confirm",(HttpContext c,Confirmation p,WorkAuthenticator s)=>s.Confirm(c,p)).RequireRateLimiting("WorkFactorProof");
        foreach(var (path,op) in new[]{("/verify","verify"),("/disable","disable"),("/recovery-codes","rotate")})
            g.MapPost(path,(HttpContext c,Proof p,WorkAuthenticator s)=>s.Prove(c,p,op)).RequireRateLimiting("WorkFactorProof");
    }
}