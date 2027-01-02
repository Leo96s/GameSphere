#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Devices;

/// <summary>What the key of a PC can reach, endpoint by endpoint.</summary>
public sealed class DeviceAccessTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const string CurrentDevice = "DELETE api/devices/current";

    private static readonly string[] Allowed =
    [
        "GET api/library",
        "GET api/library/{id:int}",
        "GET api/library/{id:int}/cover/{key:guid}",
        "GET api/library/storage",
        "POST api/library/identify-save",
        "GET api/library/{gameId:int}/saves",
        "POST api/library/{gameId:int}/saves",
        "GET api/library/{gameId:int}/achievements",
        "GET api/library/achievements/recent",
        "GET api/library/achievements/general",
        "GET api/library/progress",
        "GET api/library/medals",
        "GET api/catalog/games",
        "POST api/contact",
        "POST api/library/installed/match",
        "POST api/library/installed/import",
        "PUT api/library/{gameId:int}/sessions/{key:guid}",
        "PUT api/library/{gameId:int}/matches/{key:guid}",
        "PUT api/library/{gameId:int}/career",
        "PUT api/library/{id:int}/store-hours",
        "DELETE api/library/store-hours/epic",
        "PUT api/library/{id:int}/steam-record",
        "POST api/steam/sync",
        "POST api/library",
        "PUT api/library/{id:int}/status",
        "PUT api/library/{id:int}/color",
        "PUT api/library/{id:int}/review",
        "DELETE api/library/{id:int}/review",
        "PUT api/library/{id:int}/hours",
        "PUT api/library/{id:int}/hours/source",
        "POST api/library/{id:int}/hours/import",
        "PUT api/library/{id:int}/cover",
        "DELETE api/library/{gameId:int}",
        "GET api/library/{gameId:int}/saves/{saveId:int}/content",
        "DELETE api/library/{gameId:int}/saves/{saveId:int}",
        "GET api/steam",
        "GET api/steam/games",
        "POST api/steam/import",
        "PUT api/steam/games/{appId:int}/library/{gameId:int}",
        "GET api/devices",
        "GET api/devices/current",
        "GET api/warm-up",
        CurrentDevice,
    ];

    [Fact]
    public async Task A_pc_only_enters_the_listed_endpoints()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        var endpoints = Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(method => (Method: method, Route: endpoint.RoutePattern.RawText!.TrimStart('/'))))
            .Distinct()
            // The key stops working when the PC unlinks itself, so that goes last.
            .OrderBy(endpoint => $"{endpoint.Method} {endpoint.Route}" == CurrentDevice)
            .ToList();
        Assert.True(endpoints.Count > 50, $"Only {endpoints.Count} endpoints.");
        var entered = new List<string>();

        foreach (var (method, route) in endpoints)
        {
            // Uploads only take a form, and with another type the request does not reach their endpoint.
            object?[] bodies = method is "POST" or "PUT" ? [new { }, Form()] : [null];
            var answers = new List<HttpStatusCode>();
            foreach (var body in bodies)
            {
                answers.Add((await AsDeviceAsync(key, new HttpMethod(method), Fill(route), body)).StatusCode);
            }

            Assert.DoesNotContain(HttpStatusCode.Unauthorized, answers);
            if (answers.Any(status => status != HttpStatusCode.Forbidden))
            {
                entered.Add($"{method} {route}");
            }
        }

        Assert.Equal(Allowed.Order(StringComparer.Ordinal), entered.Order(StringComparer.Ordinal));
    }

    private static MultipartFormDataContent Form() => new() { { new ByteArrayContent([1]), "file", "save.dat" } };

    private static string Fill(string route)
    {
        var path = Regex.Replace(route, @"\{(\w+)[^}]*\}", match => match.Groups[1].Value switch
        {
            "key" => Guid.NewGuid().ToString(),
            "userCode" => "BBBB-BBBB",
            "email" => "nobody@example.test",
            "controller" => "Home",
            "action" => "Index",
            _ => "999999",
        });
        return "/" + path;
    }

    [Fact]
    public async Task The_session_cookie_does_not_help_a_pc()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        using var session = CreateAuthorizedRequest(HttpMethod.Get, "/api/library", owner);
        var cookie = $"gamesphere_access_token={session.Headers.Authorization!.Parameter}";

        foreach (var (device, path, expected) in new[]
        {
            ("gsd_wrong", "/api/library", HttpStatusCode.Unauthorized),
            (key, "/api/devices/pairings/BBBB-BBBB", HttpStatusCode.Forbidden),
            ("gsd_wrong", "/api/devices/pairings/BBBB-BBBB", HttpStatusCode.Forbidden),
        })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("Cookie", cookie);
            request.Headers.Add("Authorization", $"Device {device}");
            Assert.Equal(expected, (await Client.SendAsync(request, Token)).StatusCode);
        }
    }

    [Fact]
    public async Task A_pc_reads_only_the_library_of_its_owner()
    {
        var (owner, other) = await SeedUsersAsync();
        var mine = await CreateGameAsync(owner, "Mine");
        var foreign = await CreateGameAsync(other, "Theirs");
        var key = await PairAsync(owner);

        var list = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Get, "/api/library"));

        Assert.Equal(mine, Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
        await AssertProblemAsync(await AsDeviceAsync(key, HttpMethod.Get, $"/api/library/{foreign}"), HttpStatusCode.NotFound, "game_not_found");
    }
}
