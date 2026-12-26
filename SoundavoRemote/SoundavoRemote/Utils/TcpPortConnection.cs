using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SoundavoRemote.Utils
{
    public interface IConnection : IDisposable
    {
        string OpenConnection();
        string WriteData(string data, int expectedLinesOfResponse = 0);
        bool IsConnected { get; }
    }


    public class TcpPortConnection : IConnection
    {
        private readonly string _ipAddress;
        private readonly int _port;
        private readonly int _connectTimeoutMs;
        private readonly Socket _clientSocket;
        private readonly object _lock = new object();
        private const int SleepTime = 50; //ms
        public bool IsConnected => _clientSocket.Connected;

        public TcpPortConnection(string ipAddress, int port, int connectTimeoutMs = 300)
        {
            _connectTimeoutMs = connectTimeoutMs;
            _ipAddress = ipAddress;
            _port = port;
            _clientSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) 
            { 
                ReceiveTimeout = 200, 
                SendTimeout = 200,
                LingerState = new LingerOption(true, 0) // Close connections immediately
            };
        }

        public string OpenConnection()
        {
            lock (_lock)
            {
                if (!_clientSocket.Connected)
                {
                    var connectTask = Task.Run(() => _clientSocket.Connect(IPAddress.Parse(_ipAddress), _port));
                    if (!connectTask.Wait(_connectTimeoutMs))
                    {
                        throw new SocketException(10060); // Connection timeout
                    }
                }
            }

            return null;
        }

        public string WriteData(string data, int expectedLinesOfResponse = 0)
        {
            var match = new Regex("\\r\\n");
            var sb = new StringBuilder();
            lock (_lock)
            {
                //throw away anything left over from a reply that arrived late
                while (_clientSocket.Available > 0)
                    _clientSocket.Receive(new byte[_clientSocket.Available]);

                _clientSocket.Send(Encoding.UTF8.GetBytes(data + "\r"));
                try
                {
                    var receiveBuffer = new byte[1024];
                    int receivedBytes;
                    while ((receivedBytes = _clientSocket.Receive(receiveBuffer)) != 0)
                    {
                        var s = Encoding.ASCII.GetString(receiveBuffer, 0, receivedBytes);
                        sb.Append(s);

                        var matches = match.Matches(sb.ToString());
                        if (matches.Count == expectedLinesOfResponse + 1)
                            break;
                    }
                }
                catch (SocketException)
                {
                    //Timeout reached
                }
            }

            //If we're not expecting anything back, give it some breathing room for the next command.
            if (expectedLinesOfResponse == 0)
                Thread.Sleep(SleepTime);

            //Ditch the # deliminator
            var response = sb.ToString().Replace("#", "");  // at this point you should have all the data that
                                                            // has been received from the remote, so far.

            return response;
        }

        public void Dispose()
        {
            //_clientSocket.Disconnect(true);
            //_clientSocket.Close();
            _clientSocket.Dispose();
        }
    }
}
