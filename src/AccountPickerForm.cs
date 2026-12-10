using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DiscordLyricsStatus
{
    public enum BootAccountAction
    {
        UseAccount = 0,
        NeedSetup = 1,
        Cancelled = 2
    }

    public sealed class BootAccountChoice
    {
        public BootAccountAction Action { get; set; }
        public string AccountName { get; set; }
    }

    /// <summary>
    /// Resolve automaticamente qual conta iniciar em segundo plano:
    /// 1 conta -> entra direto; 2+ contas -> pergunta ao usuario via dialogo; 0 contas -> abre setup.
    /// </summary>
    public static class BootAccountSelector
    {
        public static BootAccountChoice Resolve(
            IList<AccountSummary> accounts,
            string directAccount,
            bool fromHandoff,
            bool hasEnvToken,
            string lastUsedAccount,
            Func<IList<AccountSummary>, string> multiAccountPicker)
        {
            if (hasEnvToken)
            {
                return new BootAccountChoice { Action = BootAccountAction.UseAccount, AccountName = "env" };
            }

            if (!string.IsNullOrWhiteSpace(directAccount))
            {
                return new BootAccountChoice { Action = BootAccountAction.UseAccount, AccountName = directAccount.Trim() };
            }

            if (fromHandoff && !string.IsNullOrWhiteSpace(lastUsedAccount))
            {
                return new BootAccountChoice { Action = BootAccountAction.UseAccount, AccountName = lastUsedAccount };
            }

            if (accounts == null || accounts.Count == 0)
            {
                return new BootAccountChoice { Action = BootAccountAction.NeedSetup };
            }

            if (accounts.Count == 1)
            {
                return new BootAccountChoice { Action = BootAccountAction.UseAccount, AccountName = accounts[0].Name };
            }

            if (multiAccountPicker != null)
            {
                string picked = multiAccountPicker(accounts);
                if (string.IsNullOrWhiteSpace(picked))
                {
                    return new BootAccountChoice { Action = BootAccountAction.Cancelled };
                }
                return new BootAccountChoice { Action = BootAccountAction.UseAccount, AccountName = picked.Trim() };
            }

            string fallback = !string.IsNullOrWhiteSpace(lastUsedAccount) ? lastUsedAccount : accounts[0].Name;
            return new BootAccountChoice { Action = BootAccountAction.UseAccount, AccountName = fallback };
        }
    }

    /// <summary>
    /// Janela leve para escolher a conta ao iniciar com o Windows quando ha 2 ou mais contas salvas.
    /// </summary>
    public sealed class AccountPickerForm : Form
    {
        private readonly ListBox _listBox;
        private readonly List<AccountSummary> _accounts;

        public string SelectedAccountName { get; private set; }

        private AccountPickerForm(IList<AccountSummary> accounts)
        {
            _accounts = new List<AccountSummary>(accounts);

            RgbColor bgCol = ThemeManager.GetEffectiveBackground();
            RgbColor accentCol = ThemeManager.GetEffectiveAccent(0);
            RgbColor textCol = ThemeManager.GetEffectiveText();

            Color formBg = Color.FromArgb(bgCol.R, bgCol.G, bgCol.B);
            Color panelBg = Color.FromArgb(
                Math.Min(255, bgCol.R + 12),
                Math.Min(255, bgCol.G + 12),
                Math.Min(255, bgCol.B + 14));
            Color fg = Color.FromArgb(textCol.R, textCol.G, textCol.B);
            Color accent = Color.FromArgb(accentCol.R, accentCol.G, accentCol.B);

            Text = "EchoStatus — Escolher Conta";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;
            ClientSize = new Size(380, 260);
            BackColor = formBg;
            ForeColor = fg;
            Font = new Font("Segoe UI", 9.5f);

            try
            {
                Icon = IconFactory.CreateTrayIcon(32);
            }
            catch
            {
            }

            var header = new Label
            {
                Text = "Selecione em qual conta iniciar em segundo plano:",
                Location = new Point(16, 14),
                Size = new Size(348, 22),
                ForeColor = fg,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };

            _listBox = new ListBox
            {
                Location = new Point(16, 44),
                Size = new Size(348, 152),
                BackColor = panelBg,
                ForeColor = fg,
                BorderStyle = BorderStyle.FixedSingle,
                ItemHeight = 22
            };

            foreach (AccountSummary acc in _accounts)
            {
                string label = string.IsNullOrEmpty(acc.Username)
                    ? acc.Name
                    : string.Format("{0}  (@{1})", acc.Name, acc.Username);
                _listBox.Items.Add(label);
            }
            if (_listBox.Items.Count > 0)
            {
                _listBox.SelectedIndex = 0;
            }
            _listBox.DoubleClick += delegate { ConfirmSelection(); };

            var okBtn = new Button
            {
                Text = "Iniciar em 2º plano",
                Location = new Point(128, 210),
                Size = new Size(146, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = accent,
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            okBtn.FlatAppearance.BorderSize = 0;
            okBtn.Click += delegate { ConfirmSelection(); };

            var cancelBtn = new Button
            {
                Text = "Sair",
                Location = new Point(282, 210),
                Size = new Size(82, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = panelBg,
                ForeColor = fg,
                Cursor = Cursors.Hand
            };
            cancelBtn.Click += delegate
            {
                SelectedAccountName = null;
                DialogResult = DialogResult.Cancel;
                Close();
            };

            AcceptButton = okBtn;
            CancelButton = cancelBtn;

            Controls.Add(header);
            Controls.Add(_listBox);
            Controls.Add(okBtn);
            Controls.Add(cancelBtn);
        }

        private void ConfirmSelection()
        {
            int idx = _listBox.SelectedIndex;
            if (idx >= 0 && idx < _accounts.Count)
            {
                SelectedAccountName = _accounts[idx].Name;
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        public static string PickAccount(IList<AccountSummary> accounts)
        {
            if (accounts == null || accounts.Count == 0) return null;
            using (var form = new AccountPickerForm(accounts))
            {
                DialogResult res = form.ShowDialog();
                return res == DialogResult.OK ? form.SelectedAccountName : null;
            }
        }
    }
}
