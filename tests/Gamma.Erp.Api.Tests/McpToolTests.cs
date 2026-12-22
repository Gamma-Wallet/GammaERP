using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using AwesomeAssertions;
using Gamma.Erp.Api.Mcp;
using ErpTools = Gamma.Erp.Api.Mcp.Tools.Erp;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Xunit;

namespace Gamma.Erp.Api.Tests;

/// <summary>
/// The MCP tools as a whole (audit item 28): every tool names its rights rule, every change asks for the user's yes (confirm) and says so, and the
/// argument check refuses a change without its yes and arguments the tool does not take. No database: these read the tools and the checks themselves.
/// </summary>
public sealed class McpToolTests
{
    private static readonly Assembly Api = typeof(ErpTools).Assembly;

    private static IEnumerable<(MethodInfo Method, string Name)> Tools() =>
        Api.GetTypes().Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Select(m => (Method: m, Tool: m.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(x => x.Tool is not null)
            .Select(x => (x.Method, x.Tool!.Name ?? x.Method.Name));

    [Fact]
    public void There_are_tools_and_their_names_are_unique()
    {
        var names = Tools().Select(t => t.Name).ToList();
        names.Should().NotBeEmpty();
        names.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Every_tool_names_its_rights_rule() =>
        FluentActions.Invoking(() => Rights.CheckEveryTool(Api)).Should().NotThrow();

    [Fact]
    public void Every_tool_and_every_argument_is_described_for_Claude()
    {
        var undescribed = Tools().SelectMany(t =>
                (t.Method.GetCustomAttribute<DescriptionAttribute>() is null ? [t.Name] : Array.Empty<string>())
                .Concat(t.Method.GetParameters()
                    .Where(p => p.ParameterType != typeof(CancellationToken) && p.GetCustomAttribute<DescriptionAttribute>() is null)
                    .Select(p => $"{t.Name}.{p.Name}")))
            .ToList();
        undescribed.Should().BeEmpty("Claude reads only the descriptions to know what a tool and its arguments do");
    }

    [Fact]
    public void A_tool_with_a_confirm_argument_tells_Claude_to_ask_for_the_users_yes()
    {
        var confirming = Tools().Where(t => t.Method.GetParameters().Any(p => p.Name == "confirm")).ToList();
        confirming.Should().NotBeEmpty();
        foreach (var (method, name) in confirming)
        {
            var confirm = method.GetParameters().Single(p => p.Name == "confirm");
            confirm.ParameterType.Should().Be<bool>($"{name}: confirm is a yes or no");
            confirm.HasDefaultValue.Should().BeFalse($"{name}: confirm must be given, so leaving it out is refused rather than taken as no");
            method.GetCustomAttribute<DescriptionAttribute>()!.Description.Should().Contain("confirm=true", $"{name} must say when to pass confirm=true");
        }
    }

    [Fact]
    public void The_yes_gate_refuses_without_confirm_and_lets_it_through_with_it()
    {
        FluentActions.Invoking(() => ErpTools.NeedsYes(false, "the invoice to post")).Should().Throw<McpException>()
            .WithMessage("*show the user the invoice to post*confirm=true*");
        FluentActions.Invoking(() => ErpTools.NeedsYes(true, "the invoice to post")).Should().NotThrow();
    }

    private static readonly JsonElement Schema = JsonElement.Parse("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string" },
            "note": { "type": "string" },
            "confirm": { "type": "boolean" }
          },
          "required": ["id", "confirm"]
        }
        """);

    private static Dictionary<string, JsonElement> Args(string json) =>
        JsonElement.Parse(json).EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());

    [Fact]
    public void The_argument_check_refuses_a_change_without_its_yes()
    {
        McpArgumentCheck.Problem(Schema, Args("""{ "id": "a" }""")).Should().Contain("confirm=true");
    }

    [Fact]
    public void The_argument_check_refuses_an_unknown_argument_and_a_missing_one()
    {
        McpArgumentCheck.Problem(Schema, Args("""{ "id": "a", "confirm": true, "nte": "typo" }""")).Should().Contain("Unknown argument 'nte'");
        McpArgumentCheck.Problem(Schema, Args("""{ "confirm": true }""")).Should().Contain("Missing argument 'id'");
    }

    [Fact]
    public void The_argument_check_lets_fitting_arguments_through()
    {
        McpArgumentCheck.Problem(Schema, Args("""{ "id": "a", "confirm": false, "note": "x" }""")).Should().BeNull("a no is the tool's own answer to give");
    }
}
