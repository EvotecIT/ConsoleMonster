"""Type at a real interactive PowerShell prompt (PSReadLine included) on a Unix terminal.

Usage: interactive_pty.py <pwsh> <steps.json> <result.json> [columns]
Steps run in order: {"send": "text"} types text, {"wait": "regex"} waits until the screen matches, and
{"mark": "name"} saves the screen under that name. The result holds the saved screens. PSReadLine keeps its history
beside the result, so the person's own history neither suggests text here nor gains these lines."""
import errno
import fcntl
import json
import os
import pty
import re
import select
import signal
import struct
import sys
import termios
import time

runtime, steps_path, result_path = sys.argv[1:4]
width, height = int(sys.argv[4]) if len(sys.argv) > 4 else 100, 40


class Screen:
    """Just enough of a terminal for a line editor and a full-screen view."""

    def __init__(self):
        self.main, self.saved, self.pending = self.blank(), None, ""
        self.row = self.column = 0

    def blank(self):
        return [[" "] * width for _ in range(height)]

    def text(self):
        return "\n".join("".join(line).rstrip() for line in self.main).rstrip()

    def feed(self, text):
        """Draws the text and returns the replies a terminal would send."""
        replies, data, index = [], self.pending + text, 0
        self.pending = ""
        while index < len(data):
            char = data[index]
            if char == "\x1b":
                match = re.compile(r"\x1b(?:\[([0-?]*)[ -/]*([@-~])|\][^\x07\x1b]*(?:\x07|\x1b\\)|[P_^][^\x1b]*\x1b\\|[()][0-9A-Za-z]|([0-9A-Za-z=><]))").match(data, index)
                if not match:
                    if len(data) - index < 4096:
                        self.pending = data[index:]
                        return replies
                    index += 1
                    continue
                index = match.end()
                if match.group(2):
                    self.control(match.group(1), match.group(2), replies)
                continue
            index += 1
            if char == "\r":
                self.column = 0
            elif char == "\n":
                self.line_feed()
            elif char == "\b":
                self.column = max(0, self.column - 1)
            elif char >= " ":
                if self.column >= width:
                    self.column = 0
                    self.line_feed()
                self.main[self.row][self.column] = char
                self.column += 1
        return replies

    def line_feed(self):
        if self.row == height - 1:
            self.main.pop(0)
            self.main.append([" "] * width)
        else:
            self.row += 1

    def control(self, parameters, final, replies):
        if parameters.startswith("?"):
            if parameters == "?1049" and final == "h":
                self.saved, self.main = (self.main, self.row, self.column), self.blank()
            elif parameters == "?1049" and final == "l" and self.saved:
                (self.main, self.row, self.column), self.saved = self.saved, None
            return
        numbers = [int(part) if part.isdigit() else 0 for part in parameters.split(";")]
        count = max(1, numbers[0])
        if final in "Hf":
            self.row = min(height, count) - 1
            self.column = min(width, max(1, numbers[1] if len(numbers) > 1 else 1)) - 1
        elif final == "A":
            self.row = max(0, self.row - count)
        elif final == "B":
            self.row = min(height - 1, self.row + count)
        elif final == "C":
            self.column = min(width - 1, self.column + count)
        elif final == "D":
            self.column = max(0, self.column - count)
        elif final == "G":
            self.column = min(width, count) - 1
        elif final == "d":
            self.row = min(height, count) - 1
        elif final == "X":
            for column in range(self.column, min(width, self.column + count)):
                self.main[self.row][column] = " "
        elif final == "K":
            start, end = {0: (self.column, width), 1: (0, self.column + 1)}.get(numbers[0], (0, width))
            for column in range(start, min(width, end)):
                self.main[self.row][column] = " "
        elif final == "J":
            if numbers[0] == 0:
                self.control("0", "K", replies)
                first, last = self.row + 1, height
            else:
                first, last = 0, height if numbers[0] >= 2 else self.row
            for row in range(first, last):
                self.main[row] = [" "] * width
        elif final == "n" and numbers[0] == 6:
            replies.append(f"\x1b[{self.row + 1};{min(width, self.column + 1)}R")
        elif final == "c" and not parameters.startswith(">"):
            replies.append("\x1b[?62;22c")


with open(steps_path, encoding="utf-8-sig") as source:
    steps = json.load(source)
pid, master = pty.fork()
if pid == 0:
    os.environ.update(TERM="xterm-256color", COLORTERM="truecolor",
                      XDG_DATA_HOME=os.path.join(os.path.dirname(os.path.abspath(result_path)), "data"))
    for name in ("CI", "TF_BUILD", "GITHUB_ACTIONS", "GITLAB_CI", "CODEX_CI", "NO_COLOR", "CONSOLEMONSTER_MODE", "COLUMNS", "LINES"):
        os.environ.pop(name, None)
    os.execv(runtime, [runtime, "-NoLogo", "-NoProfile"])
fcntl.ioctl(master, termios.TIOCSWINSZ, struct.pack("HHHH", height, width, 0, 0))
screen, marks, failure = Screen(), {}, None


def pump(seconds):
    if not select.select([master], [], [], seconds)[0]:
        return False
    try:
        chunk = os.read(master, 65536)
    except OSError as error:
        if error.errno == errno.EIO:
            return False
        raise
    for reply in screen.feed(chunk.decode("utf-8", "replace")):
        os.write(master, reply.encode())
    return bool(chunk)


try:
    for step in steps:
        if "send" in step:
            os.write(master, step["send"].encode())
        elif "mark" in step:
            marks[step["mark"]] = screen.text()
        else:
            deadline = time.monotonic() + step.get("timeout", 20)
            while not re.search(step["wait"], screen.text(), re.MULTILINE):
                if time.monotonic() > deadline:
                    raise TimeoutError(f"The screen never matched {step['wait']!r}")
                pump(0.05)
            # Let the current repaint finish, so the next key meets a waiting editor.
            while pump(0.3):
                pass
except (TimeoutError, OSError) as error:
    failure = str(error)
finally:
    marks["last"] = screen.text()
    done, _ = os.waitpid(pid, os.WNOHANG)
    if not done:
        os.kill(pid, signal.SIGKILL)
        os.waitpid(pid, 0)
    os.close(master)
    with open(result_path, "w", encoding="utf-8") as target:
        json.dump({"error": failure, "screens": marks}, target)
if failure:
    sys.stderr.write(failure + "\n" + marks["last"] + "\n")
    sys.exit(1)
