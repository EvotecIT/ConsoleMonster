using ConsoleMonster;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.TestRuns;
using ConsoleMonster.Widgets;

// A long test run in a CI log: a heartbeat line every 150 tests, so the log shows the run is alive,
// then the summary that the job summary carries too. Invented tests and timings on a simulated clock.
SimulatedClock clock = new SimulatedClock();
TestRun run = new TestRun(clock.Read);
ProgressHeartbeat heartbeat = new ProgressHeartbeat(
    "Tests",
    line => Terminal.Write(new TextBlock(line)),
        clock.Read) { Every = 150 };
string[] files = { "Mail.Tests.ps1", "Dns.Tests.ps1", "Certificates.Tests.ps1" };
run.Discovered(450);
int failed = 0;
for (int i = 1; i <= 450; i++)
{
    string file = files[(i - 1) / 150];
    if ((i - 1) % 150 == 0)
    {
        run.ContainerStarted(file, file, file, 150);
    }

    clock.Advance(TimeSpan.FromMilliseconds(140 + i % 7 * 20));
    StatusKind status = i is 131 or 274 or 388 ? StatusKind.Fail
        : i is 212 ? StatusKind.Error
        : i % 97 == 0 ? StatusKind.Skip
        : StatusKind.Pass;
    failed += status == StatusKind.Fail ? 1 : 0;
    run.TestFinished(new TestRecord(file, "checks record " + i, status)
    {
        Duration = TimeSpan.FromMilliseconds(140 + i % 7 * 20),
        Message = status == StatusKind.Fail ? "Expected 'v=spf1', but got no TXT record."
            : status == StatusKind.Error ? "The DNS query timed out after 5 s."
            : null
    });
    if (i % 150 == 0)
    {
        run.ContainerFinished(file);
    }

    heartbeat.Update(i, 450, failed > 0 ? failed + " failed" : null);
}

run.Finished();
Terminal.Write(new TestRunSummary(run.Snapshot()));
