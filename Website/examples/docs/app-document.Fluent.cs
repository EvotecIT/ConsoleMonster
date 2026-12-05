using ConsoleMonster;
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

var layout = new Rows().Content(content => {
    content.DocumentViewer(Ui.DocumentViewer()
        .Key("Runbook")
        .Label("On-call runbook")
        .Height(12)
        .Widget(runbook));
    content.Add(new Button("Refresh", "Refresh status"));
});
ConsoleApp.Run(layout);
