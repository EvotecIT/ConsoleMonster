using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

var runbook = new MarkdownView()
    .Heading(RichText.Plain("Service health"))
    .Paragraph(RichText.Plain("Check the dashboard before restarting a node."))
    .Heading(RichText.Plain("Recovery"), 2)
    .Paragraph(RichText.Plain("Drain traffic before restarting."))
    .Heading(RichText.Plain("Verification"), 2)
    .Paragraph(RichText.Plain("Wait for three consecutive healthy checks."));

var viewer = new DocumentViewer("Runbook", runbook) { Label = "On-call runbook", Height = 12 };
ConsoleApp.Run(new Rows(viewer, new Button("Refresh", "Refresh status")));
