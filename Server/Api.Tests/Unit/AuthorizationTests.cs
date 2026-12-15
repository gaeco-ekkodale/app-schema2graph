// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Gaeco.Schema2Graph.Api.Extensions;
using Gaeco.Schema2Graph.Api.Options;

namespace Gaeco.Schema2Graph.Api.Tests.Unit;

/// <summary>Every endpoint needs a token of the app's client with its client role <c>user</c> (as in BACtwin).</summary>
public class AuthorizationTests
{
    private const string Client = "app-schema2graph";

    [Theory]
    [InlineData("""{"app-schema2graph":{"roles":["user"]}}""", true)]
    [InlineData("""{"app-schema2graph":{"roles":["admin","user"]}}""", true)]
    [InlineData("""{"app-schema2graph":{"roles":["admin"]}}""", false)]
    [InlineData("""{"app-bac-twin":{"roles":["user"]}}""", false)]
    [InlineData("""{"app-schema2graph":{"roles":"user"}}""", false)]
    [InlineData("not json", false)]
    public void Only_the_role_user_of_the_own_client_counts(string resourceAccess, bool allowed) =>
        ClientRoleHandler.HasRole(resourceAccess, Client, ClientRoleRequirement.UserRole).ShouldBe(allowed);

    [Fact]
    public async Task The_default_policy_of_the_endpoints_needs_the_client_role()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions<KeycloakOptions>().Configure(o => o.ClientId = Client);
        services.AddKeycloakAuthentication(new ProductionEnvironment());
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var policy = await provider.GetRequiredService<IAuthorizationPolicyProvider>().GetDefaultPolicyAsync();

        static ClaimsPrincipal User(params Claim[] claims) => new(new ClaimsIdentity(claims, "Bearer"));

        (await authorization.AuthorizeAsync(User(new Claim("resource_access", """{"app-schema2graph":{"roles":["user"]}}""")), null, policy)).Succeeded.ShouldBeTrue();
        (await authorization.AuthorizeAsync(User(new Claim("resource_access", """{"app-bac-twin":{"roles":["user"]}}""")), null, policy)).Succeeded.ShouldBeFalse();
        (await authorization.AuthorizeAsync(User(), null, policy)).Succeeded.ShouldBeFalse();
    }

    private sealed class ProductionEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "Gaeco.Schema2Graph.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
