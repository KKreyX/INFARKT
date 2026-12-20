using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public partial class GameClient
{
    [Serializable] sealed class Presence { public bool paused; public int seconds; }
    [Serializable] sealed class Ticket { public string ip, key, folder; public int port; }
    [Serializable] sealed class Deck { public int id; public List<Card> cards; }
    [Serializable] sealed class Catalog { public List<Deck> decks = new List<Deck>(); }

    static string TicketPath => Path.Combine(Application.persistentDataPath, Application.isEditor ? "editor-return.json" : "return.json");
    static string ServerPath => Path.Combine(Application.streamingAssetsPath,"Server","InfraktServer.exe");
    string folder, resumeKey;
    float lastPulse, nextPing;
    public bool Paused {get; private set;}
    public int Seconds {get; private set;}
    public bool HasTicket => File.Exists(TicketPath);
    public async System.Threading.Tasks.Task<bool> CheckMatch()
    {
        try {
            var t=JsonUtility.FromJson<Ticket>(File.ReadAllText(TicketPath));
            if(t==null || string.IsNullOrEmpty(t.key) || t.key.Length<32 ||
                !System.Net.IPAddress.TryParse(t.ip,out var ip)) return false;
            using(var tcp=new System.Net.Sockets.TcpClient()){
                var limit=System.Threading.Tasks.Task.Delay(2200);
                var connecting=tcp.ConnectAsync(ip,t.port);
                if(await System.Threading.Tasks.Task.WhenAny(connecting,limit)!=connecting) return false;
                await connecting;
                var stream=tcp.GetStream();
                var msg=JsonUtility.ToJson(new NetworkMessage{type="Probe",data=t.key.Substring(0,16)});
                byte[] bytes=System.Text.Encoding.UTF8.GetBytes(msg+"\n");
                await stream.WriteAsync(bytes,0,bytes.Length);
                var reader=new StreamReader(stream);
                var read=reader.ReadLineAsync();
                if(await System.Threading.Tasks.Task.WhenAny(read,limit)!=read) return false;
                string result=await read;
                return !string.IsNullOrEmpty(result) && JsonUtility.FromJson<NetworkMessage>(result).type=="Available";
            }
        } catch(Exception){return false;}
    }
    public void Concede()
    {
        if(isConnected) SendMessage(new NetworkMessage{type="Concede",data="{}"});
    }
    public void CancelResume() => resumeKey = null;
    public void SetRemote() { folder=null; resumeKey=null; }

    void Update()
    {
        if(!isConnected) return;
        float now=Time.realtimeSinceStartup;
        if(now-lastPulse>16){ Disconnect(); return; }
        if(now>=nextPing)
        {
            nextPing=now+3;
            SendMessage(new NetworkMessage{type="Ping",data="{}"});
        }
    }

    void Remember(StartGameMessage start)
    {
        if(string.IsNullOrEmpty(start.resumeKey)) return;
        try {
            var ticket=new Ticket{ip=serverIP,key=start.resumeKey,folder=folder,port=serverPort};
            File.WriteAllText(TicketPath,JsonUtility.ToJson(ticket));
        } catch(Exception e){Debug.LogError(e.Message);}
    }
    void ForgetMatch()
    {
        try { File.Delete(TicketPath); } catch(IOException e){Debug.LogWarning(e.Message);}
    }
    void ResumeAccepted(StartGameMessage start)
    {
        if(string.IsNullOrEmpty(resumeKey)||resumeKey!=start.resumeKey){ Disconnect();return; }
        resumeKey=null;
        if(!GameDataManager.Instance) new GameObject("GameDataManager").AddComponent<GameDataManager>();
        GameDataManager.Instance.SetNetworkGameData(start.playerClasses,start.opponentClasses,start.playerNumber==0);
        SceneFade.Go("GameScene");
    }

    // Only the creator starts a process. Guests keep just their own ticket.
    public System.Diagnostics.Process Prepare(bool resume,out string ip,out string ready)
    {
        ip="127.0.0.1";
        ready=null;
        SetRemote();
        if(resume)
        {
            var ticket=JsonUtility.FromJson<Ticket>(File.ReadAllText(TicketPath));
            if(string.IsNullOrEmpty(ticket.key)) throw new InvalidDataException();
            resumeKey=ticket.key;
            ip=ticket.ip;
            serverPort=ticket.port;
            folder=ticket.folder;
            if(string.IsNullOrEmpty(folder)) return null;
            string marker=Path.Combine(folder,"ready");
            if(File.Exists(marker) && int.TryParse(File.ReadAllText(marker),out int id))
            {
                try {
                    using(var proc=System.Diagnostics.Process.GetProcessById(id))
                        if(!proc.HasExited && proc.ProcessName=="InfraktServer") return null;
                } catch(ArgumentException) {}
            }
            if(!File.Exists(Path.Combine(folder,"match.json"))) throw new InvalidDataException();
        }
        else
        {
            var catalog=new Catalog();
            foreach(var config in CardLibrary.Instance.classConfigs)
                if(config) catalog.decks.Add(new Deck{id=config.classId,cards=config.GenerateAllCards()});
            if(catalog.decks.Count<8) throw new InvalidDataException();
            folder=Path.Combine(Application.persistentDataPath,"Matches",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder,"cards.json"),JsonUtility.ToJson(catalog));
        }
        ready=Path.Combine(folder,"ready");
        var launch=new System.Diagnostics.ProcessStartInfo(ServerPath,
            "\""+folder+"\" "+serverPort+(resume?" restore":""))
        {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=folder
        };
        return System.Diagnostics.Process.Start(launch);
    }
}
