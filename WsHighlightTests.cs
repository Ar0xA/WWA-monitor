using System.Net;
using System.Net.Sockets;

namespace Wwa;

static class WsHighlightTests
{
    internal static void Run()
    {
        using var peer=new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        peer.Client.ReceiveTimeout=1000;
        var endpoint=(IPEndPoint)peer.Client.LocalEndPoint!;
        var now=DateTime.UtcNow.Date.AddSeconds(15);
        var worked=new HashSet<Slot>{new("SX27W",20,"FT4")};
        using var monitor=new WsHighlights(0,s=>Radio.Teams.Contains(s.Call)&&!worked.Contains(s),_=>{},()=>{});
        byte[] Frame(int type,string payload)=>Convert.FromHexString("ADBCCBDA000000020000000"+type+"000000025753"+payload);
        void Send(byte[] packet)=>monitor.Process(packet,endpoint,now);
        byte[] Decode(string msg,string mode="2B",string flags="0000",string fresh="01"){
            var bytes=System.Text.Encoding.ASCII.GetBytes(msg);
            return Frame(2,fresh+"000000000000000000000000000000000000000000000001"+mode+
                bytes.Length.ToString("X8")+Convert.ToHexString(bytes)+flags);
        }
        var ft4=Frame(1,"0000000000D6D80000000003465434");
        var ft8=Frame(1,"0000000000D6C09000000003465438");
        var call=Decode("CQ SX27W JO32");
        Send(call);Send(ft4);Send(call);Send(Decode("CQ WWA PA0ABC"));Send(Decode("SX27W PA0ABC -10"));
        Send(Decode("CQ N1W","2B","0001"));Send(Decode("CQ N1W","2B","0000","00"));
        Send(Decode("CQ N1W","7E"));
        for(int i=0;i<call.Length;i++)Send(call[..i]);
        Send(ft8);
        Send(Decode("CQ SX27W JO32","7E"));
        var ep=new IPEndPoint(IPAddress.Any,0);
        string actual=Convert.ToHexString(peer.Receive(ref ep));
        if(actual!="ADBCCBDA000000020000000D00000002575300000005535832375701FFFFFFFFE6E60000000001FFFF000000000000000001" ||
           ep.Port!=monitor.Port || peer.Available!=0)throw new Exception("Unexpected WS reply "+actual);
        byte[] Jtx(byte[] packet)=>[..packet[..12],0,0,0,6,.. "WSJT-X"u8,..packet[18..]];
        Send(Jtx(ft4));Send(Jtx(call));Send(Jtx(Decode("CQ N1W")));Send(Jtx(Frame(6,"")));
        Send(Decode("CQ SX27W JO32","7E"));
        if(!peer.Receive(ref ep).SequenceEqual(WsHighlights.Highlight("WSJT-X",2,"N1W")) ||
           !peer.Receive(ref ep).SequenceEqual(WsHighlights.Highlight("WS",2,"SX27W")) || peer.Available!=0)
            throw new Exception("Mixed client routing failed");
        foreach(bool include in new[]{false,true}){
            using var test=new WsHighlights(0,s=>Radio.Teams.Contains(s.Call)&&!worked.Contains(s),_=>{},()=>{},include);
            foreach(var client in new[]{"WS","WSJT-X"}){
                void Deliver(byte[] data)=>test.Process(client=="WS"?data:Jtx(data),endpoint,now);
                Deliver(ft4);
                Deliver(Decode("CQ SX27W",flags:"0100")); // worked
                Deliver(Decode("N1W PA0ABC -10",flags:"0100"));
                Deliver(Decode("CQ N1W",flags:"0101")); // playback
                Deliver(Decode("CQ N1W",flags:"0100"));
                Deliver(Decode("CQ SK3WWA JP82"));
                if(include&&!peer.Receive(ref ep).SequenceEqual(WsHighlights.Highlight(client,2,"N1W")))
                    throw new Exception("Missing low-confidence highlight");
                if(!peer.Receive(ref ep).SequenceEqual(WsHighlights.Highlight(client,2,"SK3WWA"))||peer.Available!=0)
                    throw new Exception("Unexpected highlight for "+client);
            }
        }
        Console.WriteLine("Passed WS and WSJT-X UDP routing, low confidence, mode switch, duplicates, replay and sender checks");
    }
}
