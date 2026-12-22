"""Signal a real app on a real PTY, or type ahead of its prompts, and check what the terminal is left with."""
import errno
import fcntl
import os
import pty
import select
import signal
import struct
import sys
import termios
import time


def start(command, result, scenario):
    master, slave = pty.openpty()
    fcntl.ioctl(slave, termios.TIOCSWINSZ, struct.pack("HHHH", 24, 80, 0, 0))
    before = termios.tcgetattr(slave)
    pid = os.fork()
    if pid == 0:
        os.close(master)
        os.setsid()
        fcntl.ioctl(slave, termios.TIOCSCTTY, 0)
        for descriptor in (0, 1, 2):
            os.dup2(slave, descriptor)
        if slave > 2:
            os.close(slave)
        env = dict(os.environ, TERM="xterm-256color", LANG="en_US.UTF-8")
        for key in ("CI", "GITHUB_ACTIONS", "TF_BUILD", "CONSOLEMONSTER_INPUT", "CONSOLEMONSTER_SNAPSHOT", "NO_COLOR"):
            env.pop(key, None)
        os.execvpe(command[0], command + ["unix-lifetime", scenario, result], env)
    return pid, master, slave, before


def drain(master, output, until, seconds, what):
    deadline = time.monotonic() + seconds
    while not until():
        if time.monotonic() >= deadline:
            raise AssertionError("%s; output %r" % (what, bytes(output[-3000:])))
        if select.select([master], [], [], 0.05)[0]:
            try:
                output.extend(os.read(master, 65536))
            except OSError as error:
                if error.errno != errno.EIO:
                    raise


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
            drain(master, output, lambda: not termios.tcgetattr(slave)[3] & termios.ICANON, 10, name + ": input never became raw")
        os.kill(pid, number)
        drain(master, output, exited, 15, name + ": the process did not end")
        while select.select([master], [], [], 0.1)[0]:
            output.extend(os.read(master, 65536))
        assert state["status"] == 0 if scenario.startswith("handled") else os.WIFSIGNALED(state["status"]) and os.WTERMSIG(state["status"]) == number \
            or os.WIFEXITED(state["status"]) and os.WEXITSTATUS(state["status"]) == 128 + number, "%s: status %s" % (name, state["status"])
        assert scenario == "prompt" or b"\x1b[?1049h" in output, name + ": the view did not use the alternate screen"
        assert not b"\x1b[?1049h" in output or last_is(output, b"\x1b[?1049l", b"\x1b[?1049h"), name + ": the alternate screen stayed on"
        assert last_is(output, b"\x1b[?25h", b"\x1b[?25l"), "%s: the cursor stayed hidden: %r" % (name, bytes(output[-300:]))
        assert not b"\x1b[?2004h" in output or last_is(output, b"\x1b[?2004l", b"\x1b[?2004h"), name + ": bracketed paste stayed on"
        after = termios.tcgetattr(slave)
        assert after[3] & termios.ICANON and after[3] & termios.ECHO and after[:4] == before[:4], name + ": input stayed raw"
    finally:
        finish(pid, master, slave, state)


def answers(command, result, typed, expected, what):
    pid, master, slave, _ = start(command, result, "answers")
    state, exited = reaper(pid)
    output = bytearray()
    try:
        drain(master, output, lambda: not termios.tcgetattr(slave)[3] & termios.ICANON and b"First" in output, 30, what + ": no prompt")
        os.write(master, typed)
        drain(master, output, exited, 15, what + ": keys were lost")
        assert state["status"] == 0, "%s: status %s: %r" % (what, state["status"], bytes(output[-2000:]))
        assert last_is(output, b"\x1b[?2004l", b"\x1b[?2004h"), what + ": bracketed paste stayed on"
        with open(result, encoding="utf-8") as stream:
            found = stream.read().splitlines()
        assert found == expected, "%s: %r" % (what, found)
        assert b"\x1b[?2004h" in output, what + ": pastes are not bracketed"
    finally:
        finish(pid, master, slave, state)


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
