using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

namespace HRMMonitor.Views;

public partial class PriorityOrderWindow : Window
{
	private sealed class PriorityItem
	{
		public string Key { get; }

		public string Display { get; }

		public int DefaultPriority { get; }

		public PriorityItem(string key, string display, int defaultPriority)
		{
			Key = key;
			Display = display;
			DefaultPriority = defaultPriority;
		}
	}

	private readonly ObservableCollection<PriorityItem> _items = new ObservableCollection<PriorityItem>();

	public Dictionary<string, int>? Result { get; private set; }

	public PriorityOrderWindow(IEnumerable<(string Key, string Display, int DefaultPriority)> entries, Dictionary<string, int>? current)
	{
		InitializeComponent();
		foreach (var entry in entries.OrderBy(e => Resolve(current, e.Key, e.DefaultPriority)))
		{
			_items.Add(new PriorityItem(entry.Key, entry.Display, entry.DefaultPriority));
		}
		ItemsList.ItemsSource = _items;
		if (_items.Count > 0)
		{
			ItemsList.SelectedIndex = 0;
		}
	}

	private static int Resolve(Dictionary<string, int>? current, string key, int fallback)
	{
		if (current != null && current.TryGetValue(key, out int value))
		{
			return value;
		}
		return fallback;
	}

	private void Up_Click(object sender, RoutedEventArgs e)
	{
		Move(-1);
	}

	private void Down_Click(object sender, RoutedEventArgs e)
	{
		Move(1);
	}

	private void Move(int delta)
	{
		int index = ItemsList.SelectedIndex;
		int target = index + delta;
		if (index < 0 || target < 0 || target >= _items.Count)
		{
			return;
		}
		_items.Move(index, target);
		ItemsList.SelectedIndex = target;
	}

	private void Reset_Click(object sender, RoutedEventArgs e)
	{
		List<PriorityItem> ordered = _items.OrderBy(i => i.DefaultPriority).ToList();
		_items.Clear();
		foreach (PriorityItem item in ordered)
		{
			_items.Add(item);
		}
		if (_items.Count > 0)
		{
			ItemsList.SelectedIndex = 0;
		}
	}

	private void Save_Click(object sender, RoutedEventArgs e)
	{
		Dictionary<string, int> result = new Dictionary<string, int>();
		for (int i = 0; i < _items.Count; i++)
		{
			result[_items[i].Key] = (i + 1) * 10;
		}
		Result = result;
		DialogResult = true;
		Close();
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		DialogResult = false;
		Close();
	}
}
