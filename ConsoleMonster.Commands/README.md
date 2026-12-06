# ConsoleMonster.Commands

Command-line parsing for tools that write with ConsoleMonster. It depends on nothing but ConsoleMonster, targets
.NET Framework 4.7.2, .NET Standard 2.0, .NET 8 and .NET 10, and works with trimming and native AOT.

```bash
dotnet add package ConsoleMonster.Commands
```

```csharp
using ConsoleMonster;
using ConsoleMonster.Commands;
using ConsoleMonster.Widgets;

var depth = new Option<int>("--depth", "-d") { Description = "Levels to follow.", DefaultValue = 2 };
var mode = new Option<string>("--mode") { Description = "How hard to look.", DefaultValue = "fast" }.AcceptOnly("fast", "thorough");
var domain = new Argument<string>("domain") { Description = "The domain to check." };

var scan = new Command("scan", "Checks a domain.") { depth, mode, domain };
scan.SetAction(context => {
    Terminal.Write(TextBlock.Plain($"Checking {context.GetValue(domain)} to depth {context.GetValue(depth)}"));
    return ExitCode.Success;
});

var app = new CommandApp("dnscheck", "Checks DNS.") { scan };
app.UseAssemblyVersion();
return await app.RunAsync(args);
```

`dnscheck scan --help` draws the help page with `HelpView`: usage, arguments, options with their defaults and accepted
values (`--mode <fast|thorough>`), and examples. `dnscheck scan example.org --dpeth 3` prints
`Unknown option '--dpeth'. Did you mean '--depth'?` to standard error and exits with 2.

## What it covers

- Subcommands with aliases and groups, options with aliases, positional arguments, and options shared by every
  subcommand (`Recursive`).
- `--name value`, `--name=value`, `--name:value`, `--` and `@file` response files; `IgnoreCase` for tools that match
  names in any case.
- Combined one-letter switches (`-xvf archive.tar`) and options whose value may be left out (`ImplicitValue`).
- Errors in the terminal's language: English, Polish, German, Spanish, French or Italian.
- Typed values without reflection: strings, numbers, `bool`, enumerations, `TimeSpan` (`30s`, `1h30m`), dates, `Guid`,
  `Version`, `Uri`, `FileInfo`, `DirectoryInfo` and arrays of them; a `Parser` for anything else.
- `AcceptOnly`, `Validate` per value and `Command.Validate` for rules across options.
- `ValueSource` for values from a configuration file, `Use` for middleware, `ExceptionHandler`, Ctrl+C cancellation.
- Exit codes: 0 success, 1 failure, 2 usage error, 130 cancelled.
- Shell completion for bash, zsh, fish and PowerShell (`ShellCompletion`, `CompletionScript`), `Complete(words)` for
  other hosts and `CommandHelp.CreateTopic` for the help page as data.
- `CommandBinding<TSettings>` for tools that keep their settings in a class.

[Command-line tools](https://consolemonster.dev/docs/commands/) has the full guide, with the help it draws.
