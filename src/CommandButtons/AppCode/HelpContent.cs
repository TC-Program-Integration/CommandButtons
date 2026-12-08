using System.Collections.Generic;

namespace CommandButtons.AppCode
{
    /// <summary>One page of the help window</summary>
    public class HelpTopic
    {
        public HelpTopic(string title, string body)
        {
            Title = title;
            Body = body;
        }

        /// <summary>
        /// Lines of text: "## " starts a heading, "- " a bullet, "1. " a numbered step, "> " a tip;
        /// **text** is bold
        /// </summary>
        public string Body { get; }

        public string Title { get; }

        public override string ToString() => Title;
    }

    /// <summary>The help shown in the tool, written for teammates who start using it</summary>
    public static class HelpContent
    {
        public static readonly IReadOnlyList<HelpTopic> Topics = new List<HelpTopic>
        {
            new HelpTopic("Getting started", @"
Command Buttons creates or updates the modern command bar button that runs a feature's command, so you don't have to add it by hand in the command designer.

## The usual day
1. Build the repo: the build writes **dist/deploy.json**, which lists the commands of each feature.
2. Deploy the feature's web resources (with the Web Resources Manager, for example).
3. **Choose repo folder...** once: pick the folder that holds **dist/**. It is remembered.
4. **Choose model-driven app...**: pick the app the buttons go to. **Choose solution...**: pick the unmanaged solution new buttons are added to. Both are remembered per environment.
5. The list shows each command of deploy.json and its state. Tick the ones to publish (missing and different ones are ticked for you).
6. **Publish selected** shows what will change, then creates or updates the buttons and publishes the app.

## Helpers
- **Reload from repo and org** (F5) reads deploy.json and the environment again, **F1** opens this help.
- Select a command to see its fields, and what differs, in the bottom pane.

> The tool never deletes a command. To remove a button, use the command designer."),

            new HelpTopic("The list", @"
Each row is one command of deploy.json. The view strip above the list helps you find the ones you need.

## View strip
- **Filter** (Ctrl+F): type part of a button label, unique name, table, location, function, state or feature. The rows that match stay. **Esc** clears the filter.
- **Group by**: None, Table, Feature or State. Each heading shows how many rows it holds, like **account (3)**. Rows without a table or feature go under **(no table)** or **(no feature)**.
- **Show up-to-date**: turn it off to hide the commands that already match deploy.json.
- The count next to them says how many rows are shown. The grouping and the up-to-date setting are remembered; the filter text is not.

## Sorting and comparing
- **Click a column heading** to sort by it, and click it again to reverse the order. The arrow in the heading shows the order. **State** sorts problems first, then missing, different and up to date.
- **Double-click a row**, or right-click it and choose **Open comparison in a window**, to see the app and deploy.json side by side in a window.
- The bottom pane shows the same two sides: **In the app now** on the left, **In deploy.json** on the right. Changed lines are highlighted.

> Ticks stay as they are when you filter, hide or regroup. A ticked command that the filter hides is still published: the count and **Publish selected** include it."),

            new HelpTopic("deploy.json", @"
The build of the starter project writes **dist/deploy.json**. Each entry of **commands** is one button:

- **uniqueName**: the unique name of the command, like **pidev_quicktask_open**. It identifies the button in the app: publishing again updates it.
- **label**: the text of the button.
- **table**: the table logical name, like **contact**.
- **location**: **form** (the form command bar) or **grid** (the main grid command bar).
- **library**: the name of the JavaScript web resource, like **pidev_/quick-task/command.js**.
- **function**: the function to run, like **QuickTask.open**.
- **parameters**: what the function receives, like **[""PrimaryControl""]**.

Optional: **icon** (a font icon like **$clientsvg:Add**), **tooltip**, **sequence** (the order of the button).

Entries with problems (a missing field, an unknown location) are listed in red with the problem, and are never published. The other entries still work."),

            new HelpTopic("States", @"
- **Missing: will be created**: the app has no command with this unique name.
- **Up to date**: the command of the app already matches deploy.json.
- **Different**: some fields differ. The bottom pane lists each one, old -> new. Only those fields are updated.
- **Web resource missing**: the library isn't in the environment yet. Deploy the web resources first, then **Reload**.
- **Table missing**: the table doesn't exist in this environment.
- **Problem in deploy.json**: fix the entry and build again.
- **Blocked**: the command is managed here, or its unique name is already used by a command of another app.

## What is compared
Name, label, table, location, button type, action (JavaScript), library, function, parameters, hidden, and icon, tooltip and order when deploy.json gives them. The order you set in the command designer is kept when deploy.json doesn't give one."),

            new HelpTopic("Publishing", @"
**Publish selected** first shows each ticked command with what will happen: **Create** with every field, or **Update** with the fields that change.

After you confirm:
1. The environment is read again. A command that changed since the preview is skipped: check it again.
2. New commands are created in the solution you picked. Updated commands are added to it when they aren't in it yet.
3. The app is published, so the buttons show up. Reload the app in the browser (Ctrl+F5) to see them.

A failure on one command doesn't stop the others; the results window says what happened to each. The ticked commands the filter hides are published too.

> Only buttons are written. The tool never deletes a command and never changes the web resources themselves."),

            new HelpTopic("Parameters", @"
Dataverse stores the parameters of a JavaScript command as a JSON list, one item per parameter, like **[{""type"":5}]** for PrimaryControl. Microsoft doesn't document these numbers.

- **PrimaryControl** (the form context) and **SelectedControl** (the grid) are known: 5 and 12, the values the command designer writes.
- For any other parameter, copy the format from a command of this environment that already passes it: right-click the list and choose **Copy parameter format from a command...**, pick the command, and say which deploy.json parameter list it stands for. It is remembered and used for that exact list.
- You can also write the raw item in deploy.json, like **{""type"":5}**: it is stored as is.

> If a button does nothing when clicked, compare its parameters with a button made in the command designer that works, and copy that format."),

            new HelpTopic("Development and test only", @"
The team writes command buttons directly only to development and test environments. Production gets them through solutions.

- The first time you publish to an environment, the tool asks whether it is a development or test environment. The answer is remembered.
- Environments labelled PROD in XrmToolBox are refused without asking.
- To change an answer, use **Settings** > **Forget environment answers**.

Reading deploy.json and the states works everywhere: nothing is written until you publish."),

            new HelpTopic("Security", @"
- **Sign-in**: the tool uses your XrmToolBox connection. It can only do what your Dataverse security role allows, and never sees passwords or tokens.
- **Network**: it talks only to the environment you are connected to, through the official SDK.
- **Writes**: nothing changes without **Publish selected**, and only for the commands you tick, after showing what will change. Commands are never deleted.
- **Production**: commands are written only to development and test environments.
- **Files**: the tool only reads dist/deploy.json; it runs nothing from the repo.
- Settings stay on your computer: the repo folder, environment addresses, the app and solution picked, and copied parameter formats."),
        };
    }
}
