using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Imago.Mcp;

/// <summary>
/// The tools that every game has.
/// </summary>
internal sealed class LiveGameTools
{
    [McpServerTool(Name = "start_game")]
    [Description("Builds the game, opens it, and runs the first code in it. Returns the id of the game and the answer of the code. It can take some minutes when the game is not built yet.")]
    public static async Task<CallToolResult> StartGame(
        LiveGames games,
        [Description("The absolute path of the repository or worktree with the code to test.")] string directory,
        [Description("The first C# code to run, like in run_code. It saves one call.")] string? code = null,
        [Description("Closes the game after the code, for a check that needs only one call. If the code fails, the game stays open.")] bool autoClose = false,
        [Description("Opens a real window, so a person can watch.")] bool show = false,
        CancellationToken cancellationToken = default
    )
    {
        if (autoClose && code == null)
        {
            throw new McpException("autoClose needs code to run.");
        }

        var game = await games.Start(directory, show, cancellationToken);
        var result = code == null
            ? new CallToolResult { Content = [] }
            : await games.Run(game.Id, code);

        bool isClosed = autoClose && result.IsError != true;
        if (isClosed)
        {
            await games.Stop(game.Id);
        }

        string state = isClosed ? "closed" : "open";
        result.Content.Insert(0, new TextContentBlock
        {
            Text = $"{game.Id} is {state}. Its screenshots are saved in {game.ScreenshotsDirectory}",
        });
        return result;
    }

    [McpServerTool(Name = "run_code")]
    [Description("Runs C# code in an open game. Returns the logs, the value of the last expression or the error, and the screenshots.")]
    public static Task<CallToolResult> RunCode(
        LiveGames games,
        [Description("The id that start_game returned.")] string gameId,
        [Description("The C# code. It can use await.")] string code
    )
    {
        return games.Run(gameId, code);
    }

    [McpServerTool(Name = "stop_game")]
    [Description("Closes an open game.")]
    public static async Task<string> StopGame(
        LiveGames games,
        [Description("The id that start_game returned.")] string gameId
    )
    {
        await games.Stop(gameId);
        return $"{gameId} is closed.";
    }
}
