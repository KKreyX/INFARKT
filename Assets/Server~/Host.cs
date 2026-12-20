using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Text;
using System.Web.Script.Serialization;
using System.Threading;
using System.Diagnostics;
using System.Security.Cryptography;

public partial class GameServer
{
    public sealed class Deck { public int id; public Card[] cards; }
    public sealed class Catalog { public Deck[] decks; }
    public sealed class Save
    {
        public LobbyGameState lobby;
        public ServerGameState state;
        public string[] keys;
        public double[] remaining;
        public long utc;
    }
    sealed class Peer
    {
        public TcpClient socket;
        public NetworkStream io;
        public int seat = -1;
        public int id;
        public bool closed;
        public void Close() { closed=true; socket.Close(); }
    }
    readonly object gate = new object();
    readonly List<Peer> peers = new List<Peer>();
    readonly Dictionary<int,Card[]> classConfigs = new Dictionary<int,Card[]>();
    LobbyGameState lobbyState = new LobbyGameState();
    string[] keys = new string[2];
    double[] remaining = {300,300};
    readonly Stopwatch clock = Stopwatch.StartNew();
    double previous, emptySince, finishedAt=-1, nextPulse, nextSave;
    int serial, workers;
    string folder;
    string Checkpoint => Path.Combine(folder,"match.json");
    static JavaScriptSerializer Codec() => new JavaScriptSerializer {MaxJsonLength=4194304,RecursionLimit=30};
    static string Encode(object o) => Codec().Serialize(o);
    static T Decode<T>(string text) => Codec().Deserialize<T>(text);
    static string NewKey()
    {
        var b=new byte[32];
        using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(b);
        return Convert.ToBase64String(b);
    }
    static void AtomicWrite(string file,string text)
    {
        File.WriteAllText(file+".new",text);
        if(File.Exists(file)) File.Replace(file+".new",file,null);
        else File.Move(file+".new",file);
    }
    void SaveMatch()
    {
        if(gameState==null) return;
        if(gameState.Winner!=0) { AtomicWrite(Path.Combine(folder,"result.json"),Encode(new { winner=gameState.Winner })); File.Delete(Checkpoint); return; }
        AtomicWrite(Checkpoint,Encode(new Save{lobby=lobbyState,state=gameState,keys=keys,
            remaining=remaining,utc=DateTime.UtcNow.Ticks}));
    }
    bool Absent(int seat) => !peers.Exists(p=>p.seat==seat);
    bool Paused => gameState!=null && (Absent(0)||Absent(1));
    void Charge()
    {
        double now=clock.Elapsed.TotalSeconds;
        double elapsed=now-previous;
        previous=now;
        if(gameState==null || gameState.Winner!=0) return;
        for(int i=0;i<2;i++) if(Absent(i)) remaining[i]-=elapsed;
        if(remaining[0]<=0 || remaining[1]<=0)
        {
            gameState.timeoutWinner=remaining[0]==remaining[1] ? -1 : remaining[0]<remaining[1] ? 2 : 1;
            Publish();
        }
    }
    void Send(Peer p,string type,object data)
    {
        if(p.closed) return;
        try {
            var bytes=Encoding.UTF8.GetBytes(Encode(new NetworkMessage{type=type,data=Encode(data)})+"\n");
            p.io.Write(bytes,0,bytes.Length);
        } catch(IOException){p.Close();} catch(ObjectDisposedException){p.Close();}
    }
    void Pulse()
    {
        foreach(var p in peers)
            Send(p,"Presence",new {paused=Paused && gameState.Winner==0,
                seconds=(int)Math.Ceiling(remaining[p.seat==0?1:0])});
    }
    void Lobby()
    {
        foreach(var p in peers) Send(p,"LobbyState",new LobbyStateMessage{gameState=lobbyState,currentPlayerSlot=p.seat});
    }
    void StartFor(Peer p,bool resume)
    {
        Send(p,resume?"Resumed":"StartGame",new StartGameMessage{
            playerNumber=p.seat,playerClasses=lobbyState.Picks(p.seat),
            opponentClasses=lobbyState.Picks(1-p.seat),resumeKey=keys[p.seat]});
    }
    void Publish()
    {
        SaveMatch();
        if(gameState.Winner!=0) finishedAt=clock.Elapsed.TotalSeconds;
        foreach(var p in peers) Send(p,"GameState",gameState.ForPlayer(p.seat+1));
    }
    void Process(Peer p,NetworkMessage m)
    {
        Charge();
        if(!peers.Contains(p))
        {
            if(m.type=="Probe"){
                int index=Array.FindIndex(keys,key=>key!=null && key.Substring(0,16)==m.data);
                bool allowed=gameState!=null && gameState.Winner==0 && index>=0 && Absent(index) && peers.Count==1;
                Send(p,allowed?"Available":"Unavailable",new {});
                p.Close();
                return;
            }
            if(gameState!=null)
            {
                if(m.type!="Resume" || gameState.Winner!=0) {p.Close();return;}
                int seat=Array.IndexOf(keys,m.data);
                if(seat<0 || !Absent(seat)) {p.Close();return;}
                p.seat=seat;
                peers.Add(p);
                StartFor(p,true);
                Pulse();
                Publish();
                return;
            }
            if(peers.Count>=2 || m.type!="Connect"){p.Close();return;}
            peers.Add(p);
            Send(p,"ConnectionResult",new ConnectionResultMessage{success=true,playerId=p.id});
            Lobby();
            return;
        }
        if(m.type=="Ping") return;
        if(gameState!=null)
        {
            if(m.type=="Concede" && gameState.Winner==0){
                gameState.timeoutWinner=2-p.seat;
                Publish();
                return;
            }
            if(!Paused && m.type=="GameAction") HandleGameAction(p.seat+1,Decode<GameActionMessage>(m.data));
            return;
        }
        switch(m.type)
        {
            case "Chat":
                string text=(m.data??"").Replace('\r',' ').Replace('\n',' ').Trim();
                if(text.Length>0 && text.Length<=160)
                    foreach(var q in peers) Send(q,"Chat",new LobbyChatMessage{sender=p.id,text=text});
                return;
            case "ChangeRole":
                int seat=Decode<ChangeRoleMessage>(m.data).targetSlot;
                if(lobbyState.Locked || !lobbyState.MoveSeat(p.seat,seat)) return;
                p.seat=seat;
                break;
            case "Ready":
                if(p.seat<0 || lobbyState.Locked) return;
                lobbyState.playerReady[p.seat]=Decode<ReadyMessage>(m.data).isReady;
                break;
            case "ClassAction":
                var a=Decode<ClassActionMessage>(m.data);
                if(!classConfigs.ContainsKey(a.classId)||!lobbyState.Choose(p.seat,a)) return;
                break;
            default:return;
        }
        Lobby();
        if(lobbyState.Complete)
        {
            keys=new[]{NewKey(),NewKey()};
            gameState=BuildGameState();
            SaveMatch();
            foreach(var q in peers) StartFor(q,false);
            Publish();
        }
    }
    void ReadPeer(Peer p)
    {
        try {
            p.socket.ReceiveTimeout=15000;
            p.socket.SendTimeout=2500;
            p.socket.NoDelay=true;
            p.io=p.socket.GetStream();
            var buffer=new byte[8192];
            using(var line=new MemoryStream())
            while(!p.closed)
            {
                int n=p.io.Read(buffer,0,buffer.Length);
                if(n==0) break;
                for(int i=0;i<n&&!p.closed;i++){
                    if(buffer[i]!=10){if(line.Length>=16384)return;line.WriteByte(buffer[i]);continue;}
                    var msg=Decode<NetworkMessage>(Encoding.UTF8.GetString(line.ToArray()));
                    line.SetLength(0);
                    lock(gate) Process(p,msg);
                }
            }
        } catch(Exception ex){Console.Error.WriteLine(ex.GetType().Name);}
        finally {
            lock(gate){
                Charge();
                if(peers.Remove(p)){
                    emptySince=clock.Elapsed.TotalSeconds;
                    if(gameState==null){lobbyState.MoveSeat(p.seat,-1); Lobby();}
                    else if(peers.Count==0 && gameState.Winner==0){
                        gameState.timeoutWinner=ServerGameState.Draw;
                        Publish();
                    }
                    else {SaveMatch();Pulse();}
                }
                workers--;
            }
            p.Close();
        }
    }
    void Run(string path,int port,bool restore)
    {
        folder=path;
        if(restore)
        {
            var s=Decode<Save>(File.ReadAllText(Checkpoint));
            gameState=s.state;lobbyState=s.lobby;keys=s.keys;remaining=s.remaining;
            previous=-Math.Max(0,TimeSpan.FromTicks(DateTime.UtcNow.Ticks-s.utc).TotalSeconds);
        }
        else
        {
            foreach(var deck in Decode<Catalog>(File.ReadAllText(Path.Combine(folder,"cards.json"))).decks)
                classConfigs.Add(deck.id,deck.cards);
            if(classConfigs.Count<8) throw new InvalidDataException();
        }
        var listener=new TcpListener(IPAddress.Any,port);
        listener.ExclusiveAddressUse=true;
        listener.Start();
        try {
            File.WriteAllText(Path.Combine(folder,"ready"),System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
            for(;;){
                lock(gate){
                    Charge();
                    double now=clock.Elapsed.TotalSeconds;
                    if(finishedAt>=0 && (peers.Count==0 || now-finishedAt>30)) break;
                    if(gameState==null && peers.Count==0 && now-emptySince>(serial==0?20:2)) break;
                    if(now>=nextPulse){Pulse();nextPulse=now+1;}
                    if(gameState!=null && gameState.Winner==0 && now>=nextSave){SaveMatch();nextSave=now+5;}
                    if(listener.Pending()){
                        var socket=listener.AcceptTcpClient();
                        if(workers>=8) socket.Close();
                        else {
                            var p=new Peer{socket=socket,id=serial++};
                            workers++;
                            new Thread(()=>ReadPeer(p)){IsBackground=true}.Start();
                        }
                    }
                }
                Thread.Sleep(40);
            }
        } finally {listener.Stop();File.Delete(Path.Combine(folder,"ready"));}
    }
    static int Main(string[] args)
    {
        try { new GameServer().Run(args[0],int.Parse(args[1]),args.Length>2 && args[2]=="restore");return 0; }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
