# cmon

`cmon` draws the [ConsoleMonster prompt](https://consolemonster.dev/docs/prompt/) in bash, zsh, fish, nushell and cmd
(through Clink). It reads the same settings and prompt theme files as the PowerShell module's `Set-ConsolePrompt`, so a
prompt saved there looks the same in every shell.

```shell
dotnet tool install --global ConsoleMonster.Cmon
```

Then add the line for your shell to its profile:

| Shell | Add to | Line |
| --- | --- | --- |
| bash | `~/.bashrc` | `eval "$(cmon init bash)"` |
| zsh | `~/.zshrc` | `eval "$(cmon init zsh)"` |
| fish | `~/.config/fish/config.fish` | `cmon init fish \| source` |

`cmon init nu` and `cmon init cmd` write the scripts for nushell and Clink. The .NET tool needs .NET 8 or later. The
zip files on each GitHub release hold a native executable that starts faster and needs no .NET at all.

[Shell prompt](https://consolemonster.dev/docs/prompt/#other-shells) has the details.