using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace CatalogoAnimes.Web;

public static class CatalogAccess
{
    public const string OwnerRole = "Responsavel";

    public static void UseCatalogAccess(this WebApplication app)
    {
        var password = app.Configuration["Catalog:OwnerPassword"];
        var allowLan = app.Configuration.GetValue<bool>("Catalog:AllowAnonymousLan");
        app.Use(async (context, next) =>
        {
            if (!string.IsNullOrWhiteSpace(password))
            {
                var loginStylesheet = context.Request.Path == "/app.css" &&
                    (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method));
                if (context.Request.Path != "/entrar" && !loginStylesheet &&
                    context.User.Identity?.IsAuthenticated != true)
                {
                    if (context.Request.Path.StartsWithSegments("/_blazor"))
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    else
                        context.Response.Redirect("/entrar");
                    return;
                }
            }
            else
            {
                var remote = context.Connection.RemoteIpAddress;
                if (remote is not null && IPAddress.IsLoopback(remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote))
                    context.User = CreateOwner("Local");
                else if (!allowLan)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsync("O acesso pela rede ainda não foi configurado.");
                    return;
                }
            }
            if ((context.Request.Path.StartsWithSegments("/origens") ||
                 context.Request.Path.StartsWithSegments("/revisao")) && !context.User.IsInRole(OwnerRole))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsync("Esta página está disponível para o responsável pelo catálogo.");
                return;
            }
            await next();
        });
    }

    public static void MapCatalogLogin(this WebApplication app)
    {
        var username = app.Configuration["Catalog:OwnerName"] ?? "responsavel";
        var password = app.Configuration["Catalog:OwnerPassword"];
        app.MapGet("/entrar", (HttpContext context, IAntiforgery antiforgery) =>
        {
            if (context.User.Identity?.IsAuthenticated == true || string.IsNullOrWhiteSpace(password))
                return Results.Redirect("/");
            return Form(context, antiforgery, false);
        });

        app.MapPost("/entrar", async (HttpContext context, IAntiforgery antiforgery) =>
        {
            if (string.IsNullOrWhiteSpace(password))
                return Results.NotFound();
            if (!await antiforgery.IsRequestValidAsync(context))
                return Results.BadRequest();
            var form = await context.Request.ReadFormAsync(context.RequestAborted);
            if (!Matches(form["usuario"].ToString(), username) | !Matches(form["senha"].ToString(), password))
                return Form(context, antiforgery, true);
            await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, CreateOwner(username));
            return Results.Redirect("/");
        });

        app.MapPost("/sair", async (HttpContext context, IAntiforgery antiforgery) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context))
                return Results.BadRequest();
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect("/");
        });
    }

    private static ClaimsPrincipal CreateOwner(string name) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.Name, name), new Claim(ClaimTypes.Role, OwnerRole)],
        CookieAuthenticationDefaults.AuthenticationScheme));

    private static bool Matches(string provided, string expected) => CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(Encoding.UTF8.GetBytes(provided)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    private static IResult Form(HttpContext context, IAntiforgery antiforgery, bool error)
    {
        var tokens = antiforgery.GetAndStoreTokens(context);
        var field = HtmlEncoder.Default.Encode(tokens.FormFieldName);
        var token = HtmlEncoder.Default.Encode(tokens.RequestToken!);
        return Results.Content($"""
            <!DOCTYPE html><html lang="pt-BR"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Entrar · Acervo Anime</title>
            <link rel="stylesheet" href="/app.css"></head>
            <body class="auth-body"><main class="auth-shell">
            <section class="auth-panel" aria-labelledby="login-title">
            <p class="brand"><span>Acervo<span class="brand-accent">Anime</span></span></p>
            <h1 id="login-title">Entrar no catálogo</h1>
            {(error ? """<p class="auth-error" role="alert">Usuário ou senha inválidos.</p>""" : "")}
            <form method="post" action="/entrar">
                <input type="hidden" name="{field}" value="{token}">
                <label>Usuário<input name="usuario" required autocomplete="username" maxlength="128"></label>
                <label>Senha<input type="password" name="senha" required autocomplete="current-password" maxlength="512"></label>
                <button type="submit">Entrar</button>
            </form>
            </section></main></body></html>
            """, "text/html; charset=utf-8", statusCode: error ? 401 : 200);
    }
}
