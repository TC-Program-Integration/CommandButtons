using CommandButtons.AppCode;
using CommandButtons.UI.Guided;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using XrmTools.UI;

namespace CommandButtons
{
    public partial class CommandButtonsControl
    {
        private HeaderBar header;
        private StepperBar stepper;
        private FooterBar footer;
        private BusyBar busyBar;
        private NoticeStrip notice;
        private Panel pagesHost;
        private Control[] pages;
        private ContextMenuStrip moreMenu;

        private void BuildShell()
        {
            header = new HeaderBar();
            stepper = new StepperBar("Get buttons", "Target & check", "Review", "Publish") { Name = "stepper" };
            stepper.StepClicked += idx =>
            {
                if (!busy && idx <= MaxReachableStep())
                {
                    GoTo(idx);
                }
            };
            header.Host(stepper);
            header.Help.Click += (s, e) => ShowHelp();
            header.More.Click += (s, e) => moreMenu.Show(header.More, new Point(0, header.More.Height));
            tips.SetToolTip(header.ThemeButton, "Switch visual theme (Light, Dark, Midnight, Forest, Sand)");
            tips.SetToolTip(header.Help, "Open Command Buttons Help (F1)");
            tips.SetToolTip(header.More, "More options: parameter formats and environment settings");

            notice = new NoticeStrip();
            notice.VisibleChanged += (s, e) => ArrangeDocking();

            busyBar = new BusyBar();
            busyBar.Stop.Visible = false;

            footer = new FooterBar();
            footer.Back.Click += (s, e) =>
            {
                if (!busy && step > StepRepo)
                {
                    GoTo(step - 1);
                }
            };
            footer.Primary.Click += (s, e) => OnPrimary();

            pagesHost = new Panel { Name = "pagesHost", Dock = DockStyle.Fill, BackColor = Look.Page };
            pages = new Control[4];

            Controls.Add(pagesHost);
            Controls.Add(busyBar);
            Controls.Add(notice);
            Controls.Add(footer);
            Controls.Add(header);
        }

        private void BuildMoreMenu()
        {
            moreMenu = new ContextMenuStrip { ShowItemToolTips = true };
            var formatsItem = new ToolStripMenuItem("Copied parameter formats...")
            {
                ToolTipText = "Show the parameter formats copied from commands, and forget them"
            };
            formatsItem.Click += (s, e) => ShowParameterFormats();

            var reloadItem = new ToolStripMenuItem("Reload from repo and org (F5)")
            {
                ToolTipText = "Read deploy.json and Dataverse commands again"
            };
            reloadItem.Click += (s, e) =>
            {
                if (!busy && manifest != null && app != null && Service != null)
                {
                    ExecuteMethod(Reload);
                }
            };

            var forgetItem = new ToolStripMenuItem("Forget environment answers...")
            {
                ToolTipText = "Ask again whether each remembered environment is development or test, at the next publish. The app and solution picks are kept."
            };
            forgetItem.Click += (s, e) => ForgetEnvironmentAnswers();

            moreMenu.Opening += (s, e) => reloadItem.Enabled = !busy && manifest != null && app != null && Service != null;
            moreMenu.Items.Add(reloadItem);
            moreMenu.Items.Add(formatsItem);
            moreMenu.Items.Add(new ToolStripSeparator());
            moreMenu.Items.Add(forgetItem);
            moreMenu.Items.Add(new ToolStripSeparator());
            moreMenu.Items.Add(ThemeToggleButton.CreateThemeSubmenu());
            Native.StyleMenu(moreMenu);
        }

        private void RegisterPage(int index, Control page)
        {
            pages[index] = page;
            page.Visible = false;
            pagesHost.Controls.Add(page);
        }

        private void GoTo(int nextStep)
        {
            step = Math.Max(StepRepo, Math.Min(StepPublish, nextStep));
            for (var i = 0; i < pages.Length; i++)
            {
                if (pages[i] != null)
                {
                    pages[i].Visible = i == step;
                }
            }

            RefreshCurrentPage();
            if (pages[step] is PageHost host)
            {
                host.Fit();
            }

            ArrangeDocking();
        }

        private int MaxReachableStep()
        {
            if (plans.Count > 0 && Selected.Count > 0)
            {
                return StepPublish;
            }

            if (manifest != null && manifest.Commands.Count > 0)
            {
                return StepReview;
            }

            return StepTarget;
        }

        private void RefreshCurrentPage()
        {
            switch (step)
            {
                case StepRepo:
                    RefreshRepoPage();
                    break;
                case StepTarget:
                    RefreshTargetPage();
                    break;
                case StepReview:
                    RefreshReviewPage();
                    break;
                case StepPublish:
                    RefreshPublishPage();
                    break;
            }

            RefreshStepper();
            UpdateGuidance();
            UpdateFooter();
        }

        private void RefreshStepper()
        {
            var max = MaxReachableStep();
            stepper.Set(step, new[] { true, max >= StepTarget, max >= StepReview, max >= StepPublish });
        }

        private void UpdateFooter()
        {
            footer.Back.Visible = step > StepRepo;
            footer.Back.Enabled = !busy;
            footer.Back.Text = step == StepPublish && publishDone ? "Back to review" : "Back";

            switch (step)
            {
                case StepRepo:
                    footer.Primary.Text = string.IsNullOrEmpty(settings.RepoFolder) ? "Choose repo folder..." : "Next";
                    footer.Primary.Enabled = !busy;
                    footer.Hint = guidanceText;
                    tips.SetToolTip(footer.Primary, "Pick the repo folder holding dist/deploy.json or continue");
                    break;

                case StepTarget:
                    footer.Primary.Text = "Reload from repo and org";
                    footer.Primary.Enabled = !busy && manifest != null && manifest.Commands.Count > 0 && app != null && Service != null;
                    footer.Hint = guidanceText;
                    tips.SetToolTip(footer.Primary, "Read dist/deploy.json and the model-driven app commands (F5)");
                    break;

                case StepReview:
                    var count = Selected.Count;
                    var prodBlocked = ConnectedName != null && EnvironmentGuard.KnownType(settings, ConnectionDetail.WebApplicationUrl, ConnectionDetail.EnvironmentText) == false;
                    footer.Primary.Text = $"Next ({count})";
                    footer.Primary.Enabled = !busy && count > 0 && !prodBlocked && plans.Count > 0;
                    footer.Hint = guidanceText;
                    tips.SetToolTip(footer.Primary, "Review summary and publish selected buttons");
                    break;

                case StepPublish:
                    if (publishDone)
                    {
                        footer.Primary.Text = "Reload and check again";
                        footer.Primary.Enabled = !busy && manifest != null && app != null && Service != null;
                        footer.Hint = "Reload to confirm every command button is now up to date.";
                        tips.SetToolTip(footer.Primary, "Read commands from repo and environment again");
                    }
                    else
                    {
                        var selectedCount = Selected.Count;
                        footer.Primary.Text = $"Publish selected ({selectedCount})";
                        footer.Primary.Enabled = !busy && selectedCount > 0 && solution != null;
                        footer.Hint = solution == null
                            ? "Pick an unmanaged solution first (Step 2)."
                            : "Shows publish preview, updates appaction records, and publishes the app.";
                        tips.SetToolTip(footer.Primary, "Preview and publish ticked buttons to Dataverse");
                    }
                    break;
            }

            footer.Primary.Apply();
            footer.Back.Apply();
            footer.PerformLayout();
        }

        private void OnPrimary()
        {
            if (busy) return;

            switch (step)
            {
                case StepRepo:
                    if (string.IsNullOrEmpty(settings.RepoFolder))
                    {
                        ChooseRepoFolder();
                    }
                    else
                    {
                        GoTo(StepTarget);
                    }
                    break;

                case StepTarget:
                    ExecuteMethod(Reload);
                    break;

                case StepReview:
                    publishDone = false;
                    GoTo(StepPublish);
                    break;

                case StepPublish:
                    if (publishDone)
                    {
                        publishDone = false;
                        ExecuteMethod(Reload);
                    }
                    else
                    {
                        ExecuteMethod(PublishSelected);
                    }
                    break;
            }
        }

        private void ArrangeDocking()
        {
            foreach (var control in new Control[] { pagesHost, busyBar, notice, footer, header })
            {
                Controls.SetChildIndex(control, Controls.Count - 1);
            }
        }

        private void SetBusy(bool running, string message = null)
        {
            busy = running;
            busyBar.Message = message ?? string.Empty;
            busyBar.SetProgress(running ? -1 : (int?)null);
            UpdateFooter();
            RefreshStepper();
            ArrangeDocking();
        }

        private void UpdateEnvironmentChip()
        {
            var name = ConnectedName;
            if (name == null)
            {
                header.Chip.Set("Not connected", Severity.Info);
                header.PerformLayout();
                return;
            }

            var known = EnvironmentGuard.KnownType(settings, ConnectionDetail.WebApplicationUrl, ConnectionDetail.EnvironmentText);
            if (known == true)
            {
                header.Chip.Set(name + ": dev/test", Severity.Good);
            }
            else if (known == false)
            {
                header.Chip.Set(name + ": production, writes blocked", Severity.Danger);
            }
            else
            {
                header.Chip.Set(name + ": type not confirmed", Severity.Warn);
            }

            header.PerformLayout();
        }

        private void UpdateGuidance()
        {
            if (string.IsNullOrEmpty(settings.RepoFolder))
            {
                guidanceText = "Choose the repo folder that holds dist/deploy.json (the build writes it).";
                return;
            }

            if (manifestError != null)
            {
                guidanceText = $"dist/deploy.json can't be read: {manifestError} Build the repo again, then Reload (F5).";
                return;
            }

            if (manifest == null || manifest.Commands.Count == 0)
            {
                guidanceText = $"{DeployManifest.RelativePath} lists no commands. Build the repo again, then Reload (F5).";
                return;
            }

            var name = ConnectedName;
            if (name == null)
            {
                guidanceText = "Connect to a development or test environment (top of XrmToolBox) to compare buttons with it.";
                return;
            }

            if (EnvironmentGuard.KnownType(settings, ConnectionDetail.WebApplicationUrl, ConnectionDetail.EnvironmentText) == false)
            {
                guidanceText = $"{name} is production: buttons aren't written there directly. Move them with a solution.";
                return;
            }

            if (app == null)
            {
                guidanceText = "Choose the model-driven app the buttons go to, to compare them with the environment.";
                return;
            }

            if (plans.Count == 0)
            {
                guidanceText = "Reload from repo and org (F5) to compare the buttons with the environment.";
                return;
            }

            var count = Selected.Count;
            if (count == 0)
            {
                var toDo = plans.Count(p => p.CanPublish);
                guidanceText = toDo == 0
                    ? "Nothing to publish: every button is up to date or has a problem."
                    : $"{toDo} to publish. Tick the buttons to write, then continue.";
                return;
            }

            if (solution == null)
            {
                guidanceText = $"{count} ticked. Choose the solution new buttons are added to first." + HiddenNote();
                return;
            }

            guidanceText = $"{count} to publish. Review them, double-click to compare, then continue." + HiddenNote();
        }

        private void ShowHelp()
        {
            var title = $"Command Buttons {typeof(CommandButtonsControl).Assembly.GetName().Version.ToString(3)} - Help";
            using (var help = new HelpForm(title, HelpContent.Topics.Select(t => new KeyValuePair<string, string>(t.Title, t.Body))))
            {
                help.ShowDialog(this);
            }
        }

        private void ShowError(string what, Exception error)
        {
            LogError($"{what}: {error}");
            notice.ShowError(what, error);
            ArrangeDocking();
        }

        private void ShowNotice(Severity severity, string text)
        {
            notice.Show(severity, text);
            ArrangeDocking();
        }
    }
}
