# Testing with Coding Agents

- [Introduction](#introduction)
- [Setup](#setup)
    - [The Scenarios Project](#the-scenarios-project)
    - [The MCP Project](#the-mcp-project)
    - [Registering the Server](#registering-the-server)
- [Adding Your Own Helpers](#adding-your-own-helpers)
    - [Scenario Methods](#scenario-methods)
    - [Custom Tools](#custom-tools)


## Introduction

The `Imago.Mcp` project is an MCP server that lets a coding agent, like Claude Code or Codex, test your game. The agent opens the game in a hidden window, runs C# in it, looks at the screenshots, and decides what to do next. It gets three tools:

| Tool | What it does |
|---|---|
| `start_game` | Builds the game, opens it, and can run the first C# code. With `autoClose`, it also closes the game after that code. |
| `run_code` | Runs C# in the open game, and returns the logs, the errors and the screenshots |
| `stop_game` | Closes the game |

The code can also run a file with `#load "path/to/file.csx"`. The path is relative to the root of the repository. This is useful for a long setup that the agent repeats.

The server does not build the game when the agent starts. The game is only built when the agent calls `start_game`.


## Setup

### The Scenarios Project

You need a console project with a class that extends `Scenario`. Reference `Imago.LiveScenarios`, start the scenario, and wait for commands:

```csharp
// The process id gives each game its own folder, so games that run at the same time do not mix their screenshots.
string outputDirectory = $"artifacts/scenarios/live-{Environment.ProcessId}";

using var game = await Scenario.StartAsync<MyGameScenario>(outputDirectory: outputDirectory);
await game.RunLive("MyGame", "MyGame.Levels");
```

The arguments of `RunLive` are the namespaces that the code of the agent can use without a `using` line.

### The MCP Project

Add another console project that references `Imago.Mcp`, and tell it where the scenarios project is:

```csharp
await GameMcpServer.Run(
    scenariosProject: "tools/Scenarios",
    instructions: "Start with `await game.StartLevel(1);`."
);
```

The agent reads the `instructions` before it uses the tools. Write there what it must know about your game.

This project must not reference your game. It is built each time an agent starts, so it must build fast.

### Registering the Server

Claude Code reads `.mcp.json`, in the root of the repository:

```json
{
    "mcpServers": {
        "game": {
            "command": "dotnet",
            "args": ["run", "-c", "Release", "--project", "tools/GameMcp"]
        }
    }
}
```

Codex reads `.codex/config.toml`:

```toml
[mcp_servers.game]
command = "dotnet"
args = ["run", "-c", "Release", "--project", "tools/GameMcp"]
startup_timeout_sec = 60
tool_timeout_sec = 900
```

The open server locks its own files. `Release` keeps those files apart from your normal `Debug` builds, so they do not fail while an agent is open.


## Adding Your Own Helpers

### Scenario Methods

The simplest helper is a public method in your scenario class. The agent can call it from `run_code`:

```csharp
public async Task StartLevel(int level)
{
    this.Service<LevelManager>().Load(level);
    await this.WaitUntil(() => this.Service<LevelManager>().IsLoaded, "the level to load");
}
```

### Custom Tools

To give the agent a separate tool, add a class to the MCP project. The tool takes the `LiveGames` and uses it to run code in the game:

```csharp
[McpServerToolType]
public static class MyTools
{
    [McpServerTool(Name = "start_level"), Description("Starts a level and returns a screenshot.")]
    public static Task<CallToolResult> StartLevel(LiveGames games, string gameId, int level)
    {
        return games.Run(gameId, $"await game.StartLevel({level}); await game.Capture(\"level\");");
    }
}
```

The attributes come from the `ModelContextProtocol` package, so the project must reference it too.
