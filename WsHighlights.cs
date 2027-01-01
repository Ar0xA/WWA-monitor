using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Avalonia.Threading;

namespace Wwa;

// WS uses the WSJT-X QDataStream format (big-endian). Never reply with radio control messages.
sealed class WsHighlights : IDisposable
{
    const uint Magic=0xadbccbda;
    readonly UdpClient socket;
    readonly Func<Slot,bool> needed;
    readonly Action<string> status;
    readonly Action logged;
    bool stopped;
    public int Port {get;}
    readonly bool includeLowConfidence;
    internal WsHighlights(int port,Func<Slot,bool> needed,Action<string> status,Action logged,bool includeLowConfidence=false)
    {
        this.includeLowConfidence=includeLowConfidence;
        this.needed=needed;this.status=status;this.logged=logged;
        socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,port));
        Port=((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }
    public void Dispose(){stopped=true;socket.Dispose();}
    public async void Listen()
    {
        status($"Waiting for WS or WSJT-X on localhost:{Port}");
        try{
            while(!stopped){
                var data=await socket.ReceiveAsync().ConfigureAwait(false);
                if(data.Buffer.Length is <16 or >4096)continue;
                await Dispatcher.UIThread.InvokeAsync(()=>{
                    if(!stopped)Process(data.Buffer,data.RemoteEndPoint,DateTime.UtcNow);
                });
            }
        }catch(Exception e) when(e is ObjectDisposedException or SocketException or OperationCanceledException){
            if(!stopped)Dispatcher.UIThread.Post(()=>{if(!stopped)status("UDP connection lost. Reopen Options and save to retry.");});
        }
    }

    ref struct Reader(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> data=bytes;
        ReadOnlySpan<byte> Take(int size){
            if(size<0 || size>data.Length)throw new InvalidDataException();
            var value=data[..size];data=data[size..];return value;
        }
        public uint U32()=>BinaryPrimitives.ReadUInt32BigEndian(Take(4));
        public ulong U64()=>BinaryPrimitives.ReadUInt64BigEndian(Take(8));
        public byte Byte()=>Take(1)[0];
        public string Text(){
            var size=U32();
            if(size==uint.MaxValue)return "";
            if(size>256)throw new InvalidDataException();
            return Encoding.UTF8.GetString(Take((int)size));
        }
    }

    internal static byte[] Highlight(string id,uint schema,string call)
    {
        using var buffer=new MemoryStream();
        void Number(uint n){
            Span<byte> bytes=stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(bytes,n);buffer.Write(bytes);
        }
        void Text(string s){var bytes=Encoding.UTF8.GetBytes(s);Number((uint)bytes.Length);buffer.Write(bytes);}
        Number(Magic);Number(schema);Number(13);Text(id);Text(call);
        // Qt RGB spec, 16-bit alpha, red, green, blue and pad. #FFE600 on the callsign only.
        buffer.Write([1,255,255,255,255,230,230,0,0,0,0]);
        buffer.Write([1,255,255,0,0,0,0,0,0,0,0]);
        buffer.WriteByte(1); // last decode period only, never add to WS's persistent highlights
        return buffer.ToArray();
    }

    // GridTracker forwards different clients from the same socket.
    readonly Dictionary<(IPEndPoint,string),(int Band,string Mode,DateTime Last)> sessions=new();
    internal void Process(byte[] packet,IPEndPoint peer,DateTime now)
    {
        if(!peer.Address.Equals(IPAddress.Loopback))return;
        try{
            var input=new Reader(packet);
            if(input.U32()!=Magic)return;
            uint schema=input.U32(),type=input.U32();
            if(schema is not (2 or 3) || type is not (1 or 2 or 5 or 6))return;
            var client=input.Text();
            if(client is not ("WS" or "WSJT-X")&&!client.StartsWith("WS - ",StringComparison.Ordinal)
                &&!client.StartsWith("WSJT-X - ",StringComparison.Ordinal))return;
            var key=(peer,client);
            if(type==1){
                int newBand=Radio.Band(input.U64()/1e6);
                string newMode=Radio.Mode(input.Text());
                foreach(var old in sessions.Where(p=>now-p.Value.Last>TimeSpan.FromSeconds(60)).Select(p=>p.Key).ToArray())
                    sessions.Remove(old);
                bool known=sessions.TryGetValue(key,out var prior);
                if(!known && sessions.Count>=32)return;
                sessions[key]=(newBand,newMode,now);
                if(!known||prior.Band!=newBand||prior.Mode!=newMode)
                    status(newBand==0||!Radio.Modes.Contains(newMode)?$"{client} outside WWA bands or modes":$"{client} · {newBand} m {newMode} · listening");
                return;
            }
            if(!sessions.TryGetValue(key,out var session))return;
            var (band,mode,lastStatus)=session;
            if(type==6){sessions.Remove(key);status($"{client} closed · {sessions.Count} active");return;}
            if(type==5){logged();return;}
            if(band==0||now-lastStatus>TimeSpan.FromSeconds(60)||now<lastStatus||input.Byte()!=1)return;
            var ms=input.U32();
            if(ms>=86400000 || (now.TimeOfDay.TotalMilliseconds-ms+86400000)%86400000>30000)return;
            input.U32();input.U64();input.U32(); // SNR, time offset, audio frequency
            var symbol=input.Text();
            if(!MatchesMode(mode,symbol))return;
            var call=Radio.Sender(input.Text());
            var confidenceFlag=input.Byte();
            if(input.Byte()!=0 || confidenceFlag>1 || (confidenceFlag==1&&!includeLowConfidence))return;
            var slot=new Slot(call,band,mode);
            if(!needed(slot))return;
            var reply=Highlight(client,schema,call);
            socket.Send(reply,reply.Length,peer);
            status($"{client} · {band} m {mode} · sent highlight for {call} at {now:HH:mm:ss} UTC");
        }catch(InvalidDataException){ /* Ignore truncated datagrams. */ }
        catch(SocketException){status("Could not send highlight");}
    }
    static bool MatchesMode(string mode,string symbol)=>mode switch{
        "FT8"=>symbol is "~" or "FT8",
        "FT4"=>symbol is "+" or "FT4",
        "FT2"=>symbol is "*" or "FT2",
        _=>Radio.Modes.Contains(mode)&&symbol==mode
    };
}
