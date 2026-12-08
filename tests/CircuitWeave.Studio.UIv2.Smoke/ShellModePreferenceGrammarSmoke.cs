using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using CircuitWeave.Studio.UIv2.Settings;

internal static class ShellModePreferenceGrammarSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("SHELL mode preference smoke: " + name);
            checks++;
        }

        static string Settings(int version, string extra = "") =>
            "{\"Version\":" + version +
            ",\"Language\":\"English\",\"Theme\":\"System\",\"Density\":\"Balanced\"," +
            "\"ReducedMotion\":true,\"Recent\":[]" + extra + "}";

        static string Mode(string jsonValue) => ",\"CSharpHlsRequestedMode\":" + jsonValue;
        static UiCSharpHlsModePreference Parse(int version, string extra = "") =>
            UiPreferenceStore.Parse(Settings(version, extra)).CSharpHlsRequestedMode;

        Check(Parse(1) == UiCSharpHlsModePreference.LegacyStrict, "v1 omission");
        Check(Parse(2) == UiCSharpHlsModePreference.Invalid, "v2 omission");
        foreach (var (canonical, expected) in new[]
        {
            ("LegacyStrict", UiCSharpHlsModePreference.LegacyStrict),
            ("Prototype", UiCSharpHlsModePreference.Prototype),
            ("Engineering", UiCSharpHlsModePreference.Engineering),
            ("Qualification", UiCSharpHlsModePreference.Qualification),
            ("Invalid", UiCSharpHlsModePreference.Invalid)
        })
        {
            Check(Parse(2, Mode(JsonSerializer.Serialize(canonical))) == expected,
                "v2 canonical " + canonical);
            Check(Parse(1, Mode(JsonSerializer.Serialize(canonical))) == UiCSharpHlsModePreference.Invalid,
                "v1 explicit " + canonical);
        }

        foreach (string invalid in new[]
        {
            "null", "0", "1", "2", "3", "true", "[]", "{}",
            "\"0\"", "\"1\"", "\"2\"", "\"3\"", "\"4\"", "\"+0\"", "\"-0\"",
            "\"legacystrict\"", "\"PROTOTYPE\"", "\"engineering\"", "\"qualification\"",
            "\" LegacyStrict\"", "\"LegacyStrict \"", "\"Prototype\\t\"",
            "\"LegacyStrict, Prototype\"", "\"\"", "\"Unknown\""
        })
        {
            Check(Parse(2, Mode(invalid)) == UiCSharpHlsModePreference.Invalid,
                "v2 refuses " + invalid);
            Check(Parse(1, Mode(invalid)) == UiCSharpHlsModePreference.Invalid,
                "v1 refuses explicit " + invalid);
        }

        Check(Parse(1, ",\"cSharpHlsRequestedMode\":\"Prototype\"") == UiCSharpHlsModePreference.Invalid,
            "v1 wrong-case property is not omission");
        Check(Parse(2, Mode("\"LegacyStrict\"") + ",\"cSharpHlsRequestedMode\":\"Prototype\"") ==
            UiCSharpHlsModePreference.Invalid, "case alias cannot coexist with canonical mode");
        Check(Parse(2, Mode("\"Prototype\"") + Mode("\"LegacyStrict\"")) ==
            UiCSharpHlsModePreference.Invalid, "duplicate mode is ambiguous");
        Check(Parse(2, Mode("\"LegacyStrict\"") + Mode("\"LegacyStrict\"")) ==
            UiCSharpHlsModePreference.Invalid, "duplicate identical mode also refuses");
        Check(Parse(1, ",\"Version\":1") == UiCSharpHlsModePreference.Invalid, "duplicate version");
        Check(Parse(1, ",\"version\":2") == UiCSharpHlsModePreference.Invalid, "version alias");
        Check(Parse(3, Mode("\"LegacyStrict\"")) == UiCSharpHlsModePreference.Invalid, "unknown version");
        Check(UiPreferenceStore.Parse("{bad-json").CSharpHlsRequestedMode ==
            UiCSharpHlsModePreference.Invalid, "malformed JSON");

        string root = Path.Combine(Path.GetTempPath(), "cw-shell-mode-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string file = Path.Combine(root, "preferences.json");
            File.WriteAllText(file, Settings(1));
            Check(UiPreferenceStore.Load(file).CSharpHlsRequestedMode == UiCSharpHlsModePreference.LegacyStrict,
                "load actual v1 omission");
            foreach (UiCSharpHlsModePreference mode in Enum.GetValues<UiCSharpHlsModePreference>())
            {
                var value = UiUserPreferences.Default with { CSharpHlsRequestedMode = mode };
                Check(UiPreferenceStore.TrySave(value, out _, file), "save " + mode);
                using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(file));
                Check(saved.RootElement.GetProperty("Version").GetInt32() == 2 &&
                    saved.RootElement.GetProperty("CSharpHlsRequestedMode").GetString() == mode.ToString(),
                    "canonical v2 serialization " + mode);
                Check(UiPreferenceStore.Load(file).CSharpHlsRequestedMode == mode, "reopen " + mode);
            }

            var valid = UiUserPreferences.Default with
                { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Engineering };
            Check(UiPreferenceStore.TrySave(valid, out _, file), "save last-good");
            byte[] original = File.ReadAllBytes(file);
            Check(!UiPreferenceStore.TrySave(valid with
                { CSharpHlsRequestedMode = (UiCSharpHlsModePreference)999 }, out _, file) &&
                File.ReadAllBytes(file).SequenceEqual(original), "invalid enum write preserves exact bytes");
            Check(!UiPreferenceStore.TrySave(valid with { Recent = null! }, out _, file) &&
                File.ReadAllBytes(file).SequenceEqual(original), "invalid payload preserves exact bytes");

            string blocked = Path.Combine(root, "blocked.json");
            Directory.CreateDirectory(blocked);
            Check(!UiPreferenceStore.TrySave(valid, out _, blocked) &&
                Directory.Exists(blocked) && File.ReadAllBytes(file).SequenceEqual(original),
                "failed replacement does not alter last-good or destination directory");
            Check(!Directory.EnumerateFiles(root, ".uiv2-*.tmp").Any(), "failed write cleans temporary file");

            string link = Path.Combine(root, "linked.json");
            bool created = false;
            try
            {
                File.CreateSymbolicLink(link, file);
                created = true;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or NotSupportedException)
            {
                Console.WriteLine("SKIP SHELL preference symlink read/write: temporary link unavailable.");
            }
            if (created)
            {
                try
                {
                    Check(UiPreferenceStore.Load(link).CSharpHlsRequestedMode ==
                        UiCSharpHlsModePreference.Invalid, "linked settings read refuses");
                    Check(!UiPreferenceStore.TrySave(UiUserPreferences.Default, out _, link) &&
                        File.ReadAllBytes(file).SequenceEqual(original) &&
                        File.ResolveLinkTarget(link, false) is not null,
                        "linked settings write refuses without changing target or link");
                }
                finally { File.Delete(link); }
            }

            File.WriteAllText(file, Settings(2, Mode("\"0\"")));
            Check(UiPreferenceStore.Load(file).CSharpHlsRequestedMode == UiCSharpHlsModePreference.Invalid,
                "numeric string on disk does not downgrade on restart");
            var refused = UiPreferenceStore.Load(file);
            Check(UiPreferenceStore.TrySave(refused, out _, file) &&
                UiPreferenceStore.Load(file).CSharpHlsRequestedMode == UiCSharpHlsModePreference.Invalid,
                "persisted refusal stays Invalid after restart");
        }
        finally { Directory.Delete(root, recursive: true); }
        return checks;
    }
}
