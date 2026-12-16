using System.Security;
using Microsoft.Win32;

namespace PetMaker;

public static class Autostart
{
    public const string Flag = "--startup";

    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static void Set(bool enabled)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Can't find the app's path.");
        var command = new List<string> { exe };
        if (Path.GetFileNameWithoutExtension(exe) == "dotnet")
            command.Add(Path.Combine(AppContext.BaseDirectory, "PetMaker.dll"));
        command.Add(Flag);

        if (OperatingSystem.IsWindows())
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if (enabled) key.SetValue("PetMaker", string.Join(" ", command.Select(c => $"\"{c}\"")));
            else key.DeleteValue("PetMaker", false);
        }
        else if (OperatingSystem.IsMacOS())
        {
            var args = string.Concat(command.Select(c => $"<string>{SecurityElement.Escape(c)}</string>"));
            Write(Path.Combine(Home, "Library", "LaunchAgents", "com.petmaker.startup.plist"), enabled,
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict>" +
                "<key>Label</key><string>com.petmaker.startup</string>" +
                $"<key>ProgramArguments</key><array>{args}</array>" +
                "<key>RunAtLoad</key><true/></dict></plist>\n");
        }
        else
        {
            var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrEmpty(config)) config = Path.Combine(Home, ".config");
            var exec = string.Join(" ", command.Select(c => $"\"{c.Replace("%", "%%")}\""));
            Write(Path.Combine(config, "autostart", "petmaker.desktop"), enabled,
                $"[Desktop Entry]\nType=Application\nName=Pet Maker\nExec={exec}\nTerminal=false\n");
        }
    }

    static void Write(string path, bool enabled, string text)
    {
        if (!enabled)
        {
            File.Delete(path);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
