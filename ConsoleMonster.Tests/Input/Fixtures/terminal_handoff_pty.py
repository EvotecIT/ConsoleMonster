"""Exercise the real app, its child PTY, input relay, resize and terminal restoration."""
import errno
import json
import fcntl
import os
import pty
import re
import select
import shutil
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


def run(dotnet, host, result, runtime=None):
    dotnet = shutil.which(dotnet) or dotnet
    master, slave = pty.openpty()
    before = termios.tcgetattr(slave)
    fcntl.ioctl(slave, termios.TIOCSWINSZ, struct.pack("HHHH", 24, 80, 0, 0))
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
        for key in ("CI", "GITHUB_ACTIONS", "CONSOLEMONSTER_INPUT", "CONSOLEMONSTER_SNAPSHOT"):
            env.pop(key, None)
        command = [dotnet, "exec", "--runtimeconfig", runtime, host] if runtime else [dotnet, host]
        os.execve(dotnet, command + ["handoff-probe", result], env)
    output = bytearray()
    status = None

    def wait_for(marker, seconds=25):
        deadline = time.monotonic() + seconds
        while marker not in output:
            if time.monotonic() >= deadline:
                raise AssertionError("missing %r in %r" % (marker, bytes(output[-2500:])))
            if select.select([master], [], [], 0.1)[0]:
                try:
                    chunk = os.read(master, 65536)
                except OSError as error:
                    if error.errno != errno.EIO:
                        raise
                    chunk = b""
                if not chunk:
                    raise AssertionError("app closed before %r: %r" % (marker, bytes(output[-2500:])))
                output.extend(chunk)

    try:
        wait_for(b"HANDOFF_BASELINE")
        before = termios.tcgetattr(slave)
        with open(result + ".start", "w", encoding="utf-8"):
            pass
        # The startup callback can hold a frame update. Acknowledge its ready
        # file while draining output, before waiting for any painted title.
        deadline = time.monotonic() + 20
        while not os.path.exists(result + ".ready") and time.monotonic() < deadline:
            if select.select([master], [], [], 0.01)[0]:
                output.extend(os.read(master, 65536))
        assert os.path.exists(result + ".ready"), "app startup callback was not reached"
        assert not termios.tcgetattr(slave)[3] & termios.ISIG, "app signal keys must remain input"
        with open(result + ".continue", "w", encoding="utf-8"):
            pass
        # Focus the second original object before handing off the screen.
        os.write(master, b"\x1b[B\x1b[15~")
        wait_for(b"CHILD_READY")
        # The child sees plain keys on the main screen; the app takes its own back when it returns.
        assert b"\x1b[>5u" in output and keyboard_stacks(output[:output.index(b"CHILD_READY")]) == [0, 0], "the child inherited the app's keyboard mode"
        fcntl.ioctl(slave, termios.TIOCSWINSZ, struct.pack("HHHH", 28, 100, 0, 0))
        os.kill(pid, signal.SIGWINCH)
        os.write(master, b"handoff-input\n")
        wait_for(b"RESUMED")
        assert keyboard_stacks(output)[1] == 1, "the app did not take its keyboard mode back"
        with open(result, encoding="utf-8") as stream:
            proof = stream.read()
        assert "exit=7" in proof, proof
        assert "focus=second" in proof, proof
        assert "CHILD_ANSWER:handoff-input" in proof, proof
        assert "CHILD_SIZE:28 100" in proof, proof
        assert "\x1b[32m" in proof, repr(proof)
        os.write(master, b"\x0f")
        wait_for(b"Last output")
        os.write(master, b" ")
        # Wait for app screen restoration before asking it to quit.
        previous = len(output)
        deadline = time.monotonic() + 5
        while len(output) == previous and time.monotonic() < deadline:
            if select.select([master], [], [], 0.1)[0]:
                output.extend(os.read(master, 65536))
        for key, marker in ((b"\x1bOS", b"invalid"), (b"\x1bOQ", b"timeout"), (b"\x1bOR", b"cancelled")):
            os.write(master, key)
            wait_for(b"RESTORED_" + marker)
            with open(result, encoding="utf-8") as stream:
                assert "restored=" + marker.decode() + ";focus=second" in stream.read()
        os.write(master, b"\x1b[20~")
        wait_for(b"HANDOFF_RESTORED")
        with open(result, encoding="utf-8") as stream:
            assert "app-cancellation=restored" in stream.read()
        after = termios.tcgetattr(slave)
        with open(result + ".modes", "w", encoding="utf-8") as stream:
            json.dump({"before": repr(before), "after": repr(after)}, stream)
        assert after == before, "terminal attributes not restored"
        with open(result + ".finish", "w", encoding="utf-8"):
            pass
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            # Darwin holds an exiting session leader until its terminal output is read.
            if select.select([master], [], [], 0.02)[0]:
                output.extend(os.read(master, 65536))
            done, child_status = os.waitpid(pid, os.WNOHANG)
            if done:
                status = child_status
                break
        else:
            raise AssertionError("app did not exit")
        assert os.waitstatus_to_exitcode(status) == 0, bytes(output[-2500:])
        assert b"\x1b[?1049l" in output and b"\x1b[?1049h" in output, "alternate screen was not handed off"
        assert keyboard_stacks(output) == [0, 0], "the keyboard mode stayed on"
        print("PTY_HANDOFF_OK: tty, colours, input, resize, exit7, focus, output view, timeout, child/app cancellation, invalid startup, modes restored")
    finally:
        # Darwin can hold a killed session leader in terminal teardown while the
        # parent keeps its replica open. Release owned PTY handles before reaping.
        os.close(master)
        os.close(slave)
        if status is None:
            try:
                os.kill(pid, signal.SIGKILL)
                deadline = time.monotonic() + 5
                while time.monotonic() < deadline:
                    done, _ = os.waitpid(pid, os.WNOHANG)
                    if done:
                        break
                    time.sleep(0.02)
                else:
                    raise AssertionError("owned child %s did not reap after PTY closure" % pid)
            except ProcessLookupError:
                pass


if __name__ == "__main__":
    run(*sys.argv[1:])
