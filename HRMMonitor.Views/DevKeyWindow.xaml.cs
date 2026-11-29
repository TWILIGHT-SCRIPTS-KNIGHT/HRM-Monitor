using System;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using HRMMonitor.Models;
using HRMMonitor.Services;
using Microsoft.Win32;

namespace HRMMonitor.Views;

public partial class DevKeyWindow : Window, IComponentConnector
{
	private readonly int _slot;

	private readonly bool _hwidLocked;

	private readonly bool _needsPasswordSet;

	private readonly DevKeyManager.DevKeyResult _reason;

	private readonly Action _onSuccess;

	public DevKeyWindow(int slot, bool hwidLocked, DevKeyManager.DevKeyResult reason, Action onSuccess)
	{
		InitializeComponent();
		_slot = slot;
		_hwidLocked = hwidLocked;
		_reason = reason;
		_onSuccess = onSuccess;
		_needsPasswordSet = !DevKeyManager.HasPassword(slot);
		SlotLbl.Text = $"Dev Key Slot {slot}  —  " + (hwidLocked ? "HWID Locked" : "Standard");
		if (DevKeyManager.NeedsUsername(slot))
		{
			UnameLabel.Visibility = Visibility.Visible;
			UnameBox.Visibility = Visibility.Visible;
			UnameHint.Visibility = Visibility.Visible;
			UnameBox.Text = DevKeyManager.GetUsername(slot);
		}
		ConfigureForReason(reason);
	}

	private void ConfigureForReason(DevKeyManager.DevKeyResult reason)
	{
		switch (reason)
		{
		case DevKeyManager.DevKeyResult.PasswordRequired:
			PwLabel.Text = "CREATE YOUR PASSWORD (set only once)";
			PwConfirmLabel.Visibility = Visibility.Visible;
			PwConfirmBox.Visibility = Visibility.Visible;
			StatusLbl.Text = "First activation — choose a password for this dev key. You cannot change it later.";
			if (_hwidLocked)
			{
				ShowHwidSection();
			}
			break;
		case DevKeyManager.DevKeyResult.PasswordWrong:
			PwLabel.Text = "ENTER PASSWORD";
			StatusLbl.Text = "Wrong password. Try again.";
			StatusLbl.Foreground = Brushes.OrangeRed;
			break;
		case DevKeyManager.DevKeyResult.HwidNotBound:
			PwLabel.Text = "ENTER PASSWORD";
			StatusLbl.Text = "This machine will be permanently bound to your dev key after activation.";
			ShowHwidSection();
			break;
		case DevKeyManager.DevKeyResult.HwidMismatch:
			PwLabel.Text = "ACCESS DENIED";
			PwBox.IsEnabled = false;
			ConfirmBtn.IsEnabled = false;
			StatusLbl.Text = "This dev key is locked to a different machine.";
			StatusLbl.Foreground = Brushes.OrangeRed;
			break;
		}
	}

	private void ShowHwidSection()
	{
		HwidSection.Visibility = Visibility.Visible;
		string text = (Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Cryptography")?.GetValue("MachineGuid") as string) ?? "unknown";
		HwidLbl.Text = $"Machine: {Environment.MachineName}\nID: {text.Substring(0, 16)}…";
	}

	private async void ConfirmBtn_Click(object sender, RoutedEventArgs e)
	{
		ConfirmBtn.IsEnabled = false;
		string password = PwBox.Password;
		if (_needsPasswordSet)
		{
			if (password != PwConfirmBox.Password)
			{
				StatusLbl.Text = "Passwords do not match.";
				StatusLbl.Foreground = Brushes.OrangeRed;
				ConfirmBtn.IsEnabled = true;
				return;
			}
			if (password.Length < 6)
			{
				StatusLbl.Text = "Password must be at least 6 characters.";
				StatusLbl.Foreground = Brushes.OrangeRed;
				ConfirmBtn.IsEnabled = true;
				return;
			}
			if (!DevKeyManager.SetPassword(_slot, password))
			{
				StatusLbl.Text = "Password already set — use your existing password.";
				StatusLbl.Foreground = Brushes.OrangeRed;
				ConfirmBtn.IsEnabled = true;
				return;
			}
		}
		AppSettings.Instance.DevPassword = password;
		if (DevKeyManager.NeedsUsername(_slot) && !string.IsNullOrWhiteSpace(UnameBox.Text))
		{
			DevKeyManager.SetUsername(_slot, UnameBox.Text);
		}
		if (_hwidLocked && !DevKeyManager.HasHwid(_slot))
		{
			DevKeyManager.BindHwid(_slot);
		}
		DevKeyManager.DevKeyResult devKeyResult = DevKeyManager.Validate(AppSettings.Instance.LicenseKey, password, out var _);
		if (devKeyResult == DevKeyManager.DevKeyResult.Valid)
		{
			// Remembered so the next launch signs this dev key in without a prompt.
			AppSettings.Instance.DevPassword = password;
		}
		else
		{
			AppSettings.Instance.DevPassword = "";
		}
		if (devKeyResult == DevKeyManager.DevKeyResult.Valid)
		{
			_onSuccess();
			Close();
			return;
		}
		StatusLbl.Text = $"Activation failed: {devKeyResult}";
		StatusLbl.Foreground = Brushes.OrangeRed;
		ConfirmBtn.IsEnabled = true;
	}

	private void CancelBtn_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}
}
