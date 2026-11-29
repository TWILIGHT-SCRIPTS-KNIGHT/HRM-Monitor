using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;

namespace HRMMonitor.Services;

public class OscService : IDisposable
{
	private UdpClient? _udp;

	private string _ip = "127.0.0.1";

	private int _port = 9000;

	private readonly Queue<DateTime> _chatboxSends = new Queue<DateTime>();

	private string _lastChatboxText = "";

	private DateTime _lastChatboxAt = DateTime.MinValue;

	private static readonly TimeSpan ChatboxWindow = TimeSpan.FromSeconds(5.0);

	private const int ChatboxBurst = 5;

	public void UpdateTarget(string ip, int port)
	{
		Configure(ip, port);
	}

	public void Configure(string ip, int port)
	{
		if (string.IsNullOrWhiteSpace(ip))
		{
			ip = "127.0.0.1";
		}
		if (port <= 0 || port > 65535)
		{
			port = 9000;
		}
		if (!(_ip == ip) || _port != port || _udp == null)
		{
			_udp?.Dispose();
			_udp = null;
			_ip = ip;
			_port = port;
			try
			{
				UdpClient udpClient = new UdpClient();
				udpClient.Connect(ip, port);
				_udp = udpClient;
			}
			catch
			{
				_udp = null;
			}
		}
	}

	private void EnsureConnected()
	{
		if (_udp == null)
		{
			Configure(_ip, _port);
		}
	}

	public void SendBpm(int bpm, string hrParam, string pctParam, int maxBpm = 255)
	{
		EnsureConnected();
		try
		{
			if (!string.IsNullOrWhiteSpace(hrParam))
			{
				Send(OscInt(hrParam, bpm));
			}
			if (!string.IsNullOrWhiteSpace(pctParam) && pctParam != hrParam)
			{
				Send(OscFloat(pctParam, (float)Math.Clamp((double)bpm / (double)maxBpm, 0.0, 1.0)));
			}
		}
		catch
		{
		}
	}

	public void SendChatbox(string text, bool forceNow = false)
	{
		EnsureConnected();
		DateTime now = DateTime.UtcNow;
		while (_chatboxSends.Count > 0 && now - _chatboxSends.Peek() >= ChatboxWindow)
		{
			_chatboxSends.Dequeue();
		}
		bool duplicate = text == _lastChatboxText && now - _lastChatboxAt < TimeSpan.FromSeconds(2.0);
		if (!forceNow && (_chatboxSends.Count >= ChatboxBurst || duplicate))
		{
			return;
		}
		try
		{
			Send(OscChatbox(text));
			_chatboxSends.Enqueue(now);
			_lastChatboxText = text;
			_lastChatboxAt = now;
		}
		catch
		{
		}
	}

	public void SendFloat(string address, float value)
	{
		if (string.IsNullOrWhiteSpace(address))
		{
			return;
		}
		EnsureConnected();
		try
		{
			Send(OscFloat(address, value));
		}
		catch
		{
		}
	}

	public void SendInt(string address, int value)
	{
		if (string.IsNullOrWhiteSpace(address))
		{
			return;
		}
		EnsureConnected();
		try
		{
			Send(OscInt(address, value));
		}
		catch
		{
		}
	}

	public void SendBool(string address, bool value)
	{
		if (string.IsNullOrWhiteSpace(address))
		{
			return;
		}
		EnsureConnected();
		try
		{
			Send(OscBool(address, value));
		}
		catch
		{
		}
	}

	private void Send(byte[] packet)
	{
		_udp?.Send(packet, packet.Length);
	}

	private static byte[] OscFloat(string address, float value)
	{
		List<byte> list = new List<byte>();
		list.AddRange(OscString(address));
		list.AddRange(OscString(",f"));
		list.AddRange(OscFloatBytes(value));
		return list.ToArray();
	}

	private static byte[] OscInt(string address, int value)
	{
		List<byte> list = new List<byte>();
		list.AddRange(OscString(address));
		list.AddRange(OscString(",i"));
		list.AddRange(OscIntBytes(value));
		return list.ToArray();
	}

	private static byte[] OscIntBytes(int value)
	{
		byte[] bytes = BitConverter.GetBytes(value);
		if (BitConverter.IsLittleEndian)
		{
			Array.Reverse(bytes);
		}
		return bytes;
	}

	private static byte[] OscBool(string address, bool value)
	{
		List<byte> list = new List<byte>();
		list.AddRange(OscString(address));
		list.AddRange(OscString(value ? ",T" : ",F"));
		return list.ToArray();
	}

	private static byte[] OscChatbox(string text)
	{
		List<byte> list = new List<byte>();
		list.AddRange(OscString("/chatbox/input"));
		list.AddRange(OscString(",sTF"));
		list.AddRange(OscString(text));
		return list.ToArray();
	}

	private static byte[] OscString(string s)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(s);
		byte[] array = new byte[(bytes.Length + 4) / 4 * 4];
		Array.Copy(bytes, array, bytes.Length);
		return array;
	}

	private static byte[] OscFloatBytes(float value)
	{
		byte[] bytes = BitConverter.GetBytes(value);
		if (BitConverter.IsLittleEndian)
		{
			Array.Reverse(bytes);
		}
		return bytes;
	}

	public void Dispose()
	{
		_udp?.Dispose();
		_udp = null;
	}
}
