"""Signal a real app on a real PTY, or type ahead of its prompts, and check what the terminal is left with."""
import errno
import fcntl
import os
import pty
import re
import select
import signal
import struct
import sys
import termios
import time


def keyboard_stacks(output):
    """The keyboard modes left on the main and the alternate screen, which a terminal keeps apart."""
    stacks, screen = [0, 0], 0
    for match in re.finditer(rb"\x1b\[(\?1049[hl]|>5u|<u)", bytes(output)):
        control = match.group(1)
        if control.startswith(b"?"):
            screen = 1 if control.endswith(b"h") else 0
        else:
            stacks[screen] += 1 if control.startswith(b">") else -1
            assert 0 <= stacks[screen] <= 1, "keyboard mode pushed twice or popped without a push: %r" % bytes(output[-300:])
    return stacks


def start(command, result, scenario):
    master, slave = pty.openpty()
    fcntl.ioctl(slave, termios.TIOCSWINSZ, struct.pack("HHHH", 24, 80, 0, 0))
    before = modes(master)
    pid = os.fork()
    if pid == 0:
        os.close(master)
        os.setsid()
        fcntl.ioctl(slave, termios.TIOCSCTTY, 0)
        for descriptor in (0, 1, 2):
            os.dup2(slave, descriptor)
        if slave > 2:
            os.close(slave)
        env = dict(os.environ, TERM="xterm-256color", LANG="en_US.UTF-8", CONSOLEMONSTER_KEYBOARD="enhanced")
        for key in ("CI", "GITHUB_ACTIONS", "TF_BUILD", "CONSOLEMONSTER_INPUT", "CONSOLEMONSTER_SNAPSHOT", "NO_COLOR"):
            env.pop(key, None)
        os.execvpe(command[0], command + ["unix-lifetime", scenario, result], env)
    return pid, master, slave, before


def receive(master, output):
    """Read what is waiting. False once the terminal is closed, which macOS reports as endless empty reads."""
    try:
        data = os.read(master, 65536)
    except OSError as error:
        if error.errno != errno.EIO:
            raise
        data = b""
    output.extend(data)
    return bool(data)


def modes(master):
    """The terminal's settings. macOS closes the slave when its session leader exits, but the master still reports them."""
    value = termios.tcgetattr(master)[:4]
    if sys.platform == "darwin":
        value[3] &= ~0x20000000  # PENDIN, which the kernel sets itself on the way back to line input.
    return value


def drain(master, output, until, seconds, what):
    deadline = time.monotonic() + seconds
    while not until():
        if time.monotonic() >= deadline:
            raise AssertionError("%s; output %r" % (what, bytes(output[-3000:])))
        if select.select([master], [], [], 0.05)[0] and not receive(master, output):
            time.sleep(0.05)


def reaper(pid):
    state = {}

    def exited():
        if "status" not in state:
            done, status = os.waitpid(pid, os.WNOHANG)
            if done:
                state["status"] = status
        return "status" in state
    return state, exited


def finish(pid, master, slave, state):
    os.close(master)
    os.close(slave)
    if "status" not in state:
        os.kill(pid, signal.SIGKILL)
        os.waitpid(pid, 0)


def last_is(output, wanted, unwanted):
    return output.rfind(wanted) > output.rfind(unwanted)


def signalled(command, result, scenario, number):
    name = "%s after %s" % (scenario, signal.Signals(number).name)
    pid, master, slave, before = start(command, result, scenario)
    state, exited = reaper(pid)
    output = bytearray()
    try:
        drain(master, output, lambda: b"PROBE_READY" in output, 30, name + ": the view never opened")
        if scenario in ("app", "prompt"):
            drain(master, output, lambda: not modes(master)[3] & termios.ICANON, 10, name + ": input never became raw")
            drain(master, output, lambda: sum(keyboard_stacks(output)) > 0, 10, name + ": Shift+Enter cannot be told from Enter")
        os.kill(pid, number)
        drain(master, output, exited, 15, name + ": the process did not end")
        while select.select([master], [], [], 0.1)[0] and receive(master, output):
            pass
        assert state["status"] == 0 if scenario.startswith("handled") else os.WIFSIGNALED(state["status"]) and os.WTERMSIG(state["status"]) == number \
            or os.WIFEXITED(state["status"]) and os.WEXITSTATUS(state["status"]) == 128 + number, "%s: status %s" % (name, state["status"])
        assert scenario == "prompt" or b"\x1b[?1049h" in output, name + ": the view did not use the alternate screen"
        assert not b"\x1b[?1049h" in output or last_is(output, b"\x1b[?1049l", b"\x1b[?1049h"), name + ": the alternate screen stayed on"
        assert last_is(output, b"\x1b[?25h", b"\x1b[?25l"), "%s: the cursor stayed hidden: %r" % (name, bytes(output[-300:]))
        assert not b"\x1b[?2004h" in output or last_is(output, b"\x1b[?2004l", b"\x1b[?2004h"), name + ": bracketed paste stayed on"
        after = modes(master)
        assert after[3] & termios.ICANON and after[3] & termios.ECHO and after == before, name + ": input stayed raw"
        assert keyboard_stacks(output) == [0, 0], name + ": the keyboard mode stayed on"
    finally:
        finish(pid, master, slave, state)


def answers(command, result, typed, expected, what):
    pid, master, slave, _ = start(command, result, "answers")
    state, exited = reaper(pid)
    output = bytearray()
    try:
        drain(master, output, lambda: not modes(master)[3] & termios.ICANON and b"First" in output, 30, what + ": no prompt")
        os.write(master, typed)
        drain(master, output, exited, 15, what + ": keys were lost")
        assert state["status"] == 0, "%s: status %s: %r" % (what, state["status"], bytes(output[-2000:]))
        assert last_is(output, b"\x1b[?2004l", b"\x1b[?2004h"), what + ": bracketed paste stayed on"
        with open(result, encoding="utf-8") as stream:
            found = stream.read().splitlines()
        assert found == expected, "%s: %r" % (what, found)
        assert b"\x1b[?2004h" in output, what + ": pastes are not bracketed"
        assert b"\x1b[>5u" in output and keyboard_stacks(output) == [0, 0], what + ": the keyboard mode is not balanced"
    finally:
        finish(pid, master, slave, state)


def expired(number, frame):
    raise AssertionError("the check did not finish within 90 seconds")


def main(dotnet, host, runtime, result):
    command = [dotnet, "exec", "--runtimeconfig", runtime, host]
    checks = [lambda path, s=scenario, n=number: signalled(command, path, s, n)
              for scenario in ("live", "app", "prompt") for number in (signal.SIGTERM, signal.SIGHUP)]
    checks += [lambda path, s=scenario, n=number: signalled(command, path, s, n)
               for scenario in ("handled", "handled-first") for number in (signal.SIGTERM, signal.SIGHUP)]
    checks += [lambda path, t=typed, e=expected, w=what: answers(command, path, t, e, w) for typed, expected, what in (
        (b"one\rtwo \xc5\xbb\rthree\n", ["one", "two \u017b", "three"], "typed ahead"),
        (b"one\r\ntwo\rthree\n", ["one", "two", "three"], "typed ahead with CRLF"),
        (b"\x1b[200~a\rb\x1b[201~\rtwo\rthree\n", ["a b", "two", "three"], "multi-line paste"))]
    # Every check owns its PTY and result file, so they run side by side, each in its own process.
    workers = []
    for index, check in enumerate(checks):
        pid = os.fork()
        if pid == 0:
            code = 1
            # Longer than all the waits of one check together, so a check that stops moving fails instead of hanging the run.
            signal.signal(signal.SIGALRM, expired)
            signal.alarm(90)
            try:
                check(result + str(index))
                code = 0
            except BaseException as error:
                os.write(1, ("%s: %s\n" % (type(error).__name__, error)).encode())
            os._exit(code)
        workers.append(pid)
    failed = [pid for pid in workers if os.waitpid(pid, 0)[1] != 0]
    print("%d of %d terminal checks passed" % (len(checks) - len(failed), len(checks)))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(*sys.argv[1:]))
