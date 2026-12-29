using System;
using System.Collections.Generic;
using Imago.Support;
using Microsoft.Extensions.Logging;
using NeoVeldrid;
using NeoVeldrid.SPIRV;

namespace Imago.Rendering;

/// <summary>
/// Provides static methods for compiling GLSL shader code into NeoVeldrid-compatible shader objects.
/// </summary>
public static class ShaderCompiler
{
    /// <summary>
    /// Compiles vertex and fragment GLSL shader code into NeoVeldrid <see cref="NeoVeldrid.Shader"/> objects.
    /// </summary>
    /// <param name="gd">The <see cref="GraphicsDevice"/> used for creating shader resources.</param>
    /// <param name="vertexCode">The GLSL source code for the vertex shader.</param>
    /// <param name="fragmentCode">The GLSL source code for the fragment shader.</param>
    /// <param name="macros">Optional: A collection of <see cref="MacroDefinition"/> to apply during compilation.</param>
    /// <returns>An array containing the compiled vertex and fragment <see cref="NeoVeldrid.Shader"/> objects.</returns>
    public static NeoVeldrid.Shader[] CompileShaders(GraphicsDevice gd, string vertexCode, string fragmentCode, IEnumerable<MacroDefinition>? macros = null)
    {
        var macroDefinitions = GetMacroDefinitions(macros, gd.BackendType);
        var debug = IsDebug(gd.BackendType);
        var options = new GlslCompileOptions(debug, macroDefinitions);
        var vertGlslShader = CompileGlslToSpirv(vertexCode, ShaderStages.Vertex, options);
        var fragGlslShader = CompileGlslToSpirv(fragmentCode, ShaderStages.Fragment, options);
        return gd.ResourceFactory.CreateFromSpirv(vertGlslShader, fragGlslShader);
    }

    private static bool IsDebug(GraphicsBackend backendType)
    {
        return true; // I don't know wh but if I deactivate debug mode, the Vulkan validation layer complains about an invalid shader bytecode
#if DEBUG
        //return true;
#else
        //return backendType == GraphicsBackend.OpenGL || backendType == GraphicsBackend.OpenGLES;
#endif
    }

    private static MacroDefinition[] GetMacroDefinitions(IEnumerable<MacroDefinition>? macros, GraphicsBackend backend)
    {
        var list = macros == null ? new List<MacroDefinition>() : new List<MacroDefinition>(macros);
        switch (backend)
        {
            case GraphicsBackend.Direct3D11:
                list.Add(new MacroDefinition("D3D11"));
                break;
            case GraphicsBackend.Vulkan:
                // The "VULKAN" macro is defined automatically by NeoVeldrid SPIRVCompiler.
                break;
            case GraphicsBackend.OpenGL:
                list.Add(new MacroDefinition("OPENGL"));
                break;
            case GraphicsBackend.OpenGLES:
                list.Add(new MacroDefinition("OPENGLES"));
                break;
            default:
                break;
        }
        return list.ToArray();
    }

    private static ShaderDescription CompileGlslToSpirv(string sourceText, ShaderStages stage, GlslCompileOptions options)
    {
        try
        {
            var result = SpirvCompilation.CompileGlslToSpirv(sourceText, stage.ToString(), stage, options);
            return new ShaderDescription(stage, result.SpirvBytes, "main");
        }
        catch (SpirvCompilationException e)
        {
            // Errors with a line number start with "GLSL compilation failed: Fragment:145: ..."
            string prefix = "compilation failed: " + stage.ToString() + ":";
            if (e.Message.Contains(prefix, StringComparison.OrdinalIgnoreCase)
                && TryParseError(e.Message, out int lineNumber, out string message))
            {
                string[] sourceCodeLines = sourceText.Split('\n');
                int linesRange = 3; // Show 3 lines before and after the error
                int startLine = lineNumber - linesRange;
                int endLine = lineNumber + linesRange;
                startLine = Math.Max(1, startLine);
                endLine = Math.Min(sourceCodeLines.Length, endLine);

                string exceptionStr = "Compilation failed at line " + lineNumber + ":\n";
                exceptionStr += message + "\n";
                exceptionStr += "Source code:\n";

                for (int i = startLine; i <= endLine; i++)
                {
                    // pad the line number with spaces
                    string lineNumberStr = i.ToString().PadLeft(5) + ": ";

                    exceptionStr += lineNumberStr + sourceCodeLines[i - 1] + "\n";
                    if (i == lineNumber)
                        exceptionStr += new string(' ', lineNumberStr.Length) + "^^^^ ERROR HERE ^^^^\n";
                }
                Log.Default.LogDebug("Shader source:\n{Source}", sourceText);
                throw new Exception(exceptionStr);
            }

            throw;
        }
    }

    private static bool TryParseError(string originalExceptionMessage, out int lineNumber, out string errorMessage)
    {
        // The format is "GLSL compilation failed: FileName:LineNumber:ErrorMessage".
        // The ErrorMessage can contain colons. Some errors, like a missing main function, have no LineNumber.

        string[] parts = originalExceptionMessage.Split(':', 4);
        if (parts.Length < 4 || !int.TryParse(parts[2], out lineNumber))
        {
            lineNumber = 0;
            errorMessage = string.Empty;
            return false;
        }

        errorMessage = parts[3];
        return true;
    }
}
