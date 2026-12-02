using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

internal static class SmartMergeAutoConfig
{
    [InitializeOnLoadMethod]
    private static void Initialize()
    {
        EditorApplication.delayCall += Configure;
    }

    private static void Configure()
    {
        try
        {
            string root = Path.GetDirectoryName(Application.dataPath);
            string executable = Application.platform == RuntimePlatform.WindowsEditor
                ? "UnityYAMLMerge.exe"
                : "UnityYAMLMerge";
            string tool = Path.Combine(EditorApplication.applicationContentsPath, "Tools", executable);
            if (!File.Exists(tool))
                throw new FileNotFoundException("UnityYAMLMerge was not found.", tool);

            if (!Directory.Exists(Path.Combine(root, ".git")) && !File.Exists(Path.Combine(root, ".git")))
                return;

            string git = FindGit();
            string shellPath = tool.Replace(Path.DirectorySeparatorChar, '/').Replace("'", "'\"'\"'");
            string driver = $"'{shellPath}' merge -p \"%O\" \"%B\" \"%A\" \"%A\"";
            const string key = "merge.unityyamlmerge.driver";
            int exit = RunGit(git, root, "--get", key, out string current);
            if (exit == 0 && current.TrimEnd('\r', '\n') == driver)
                return;
            RunGit(git, root, "--replace-all", key + " " + QuoteArgument(driver), out _);
            Debug.Log("[Smart Merge] Configured for this Git clone.");
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Smart Merge] {exception.Message}");
        }
    }

    private static string FindGit()
    {
        bool windows = Application.platform == RuntimePlatform.WindowsEditor;
        string executable = windows ? "git.exe" : "git";
        string path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string folder in path.Split(Path.PathSeparator))
        {
            if (!Path.IsPathRooted(folder.Trim('"')))
                continue;
            string candidate = Path.Combine(folder.Trim('"'), executable);
            if (File.Exists(candidate))
                return candidate;
        }

        if (windows)
        {
            string desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitHubDesktop");
            if (Directory.Exists(desktop))
            {
                string bundled = Directory.GetDirectories(desktop, "app-*")
                    .OrderByDescending(folder => Version.TryParse(Path.GetFileName(folder).Substring(4), out var version) ? version : new Version())
                    .Select(folder => Path.Combine(folder, "resources", "app", "git", "cmd", "git.exe"))
                    .FirstOrDefault(File.Exists);
                if (bundled != null)
                    return bundled;
            }
        }
        else if (Application.platform == RuntimePlatform.OSXEditor)
        {
            const string bundled = "/Applications/GitHub Desktop.app/Contents/Resources/app/git/bin/git";
            if (File.Exists(bundled))
                return bundled;
        }

        throw new FileNotFoundException("Git was not found in PATH or in the default GitHub Desktop installation.");
    }

    private static string QuoteArgument(string value)
    {
        return "\"" + Regex.Replace(value, "(\\\\*)(\"|$)", match =>
            new string('\\', match.Groups[1].Length * 2 + (match.Groups[2].Length > 0 ? 1 : 0))
            + match.Groups[2].Value) + "\"";
    }

    private static int RunGit(string git, string root, string action, string arguments, out string output)
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = git,
            WorkingDirectory = root,
            Arguments = $"config --local {action} {arguments}",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(5000))
        {
            process.Kill();
            throw new TimeoutException("Git config timed out.");
        }
        output = stdout.GetAwaiter().GetResult();
        string error = stderr.GetAwaiter().GetResult();
        if (process.ExitCode != 0 && !(action == "--get" && process.ExitCode == 1 && error.Length == 0))
            throw new InvalidOperationException(error.Trim());
        return process.ExitCode;
    }
}
