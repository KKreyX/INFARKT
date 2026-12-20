using System;
using System.Collections.Generic;


[Serializable]
public class NetworkMessage
{
    public string type;
    public string data;
}

[Serializable]
public class LobbyGameState
{
    public bool[] playerExists = new bool[2];
    public bool[] playerReady = new bool[2];
    // Each player bans twice and picks twice.
    static readonly int[] Actors = { 0, 1, 0, 1, 0, 1, 0, 1 };
    const string Actions = "BBPPBBPP";
    public bool Locked => Seated && playerReady[0] && playerReady[1];
    public int step;
    public int[] bannedClasses = { -1, -1, -1, -1 };
    public int[] player0Classes = { -1, -1 };
    public int[] player1Classes = { -1, -1 };
    public bool Seated => playerExists[0] && playerExists[1];
    public bool Complete => Locked && step == Actors.Length;
    public int Turn => Locked && !Complete ? Actors[step] : -1;
    public static bool IsBan(int index) => Actions[index] == 'B';
    public bool Banning => Turn >= 0 && IsBan(step);
    public int[] Picks(int slot) => slot == 0 ? player0Classes : player1Classes;
    public bool Banned(int id) => Array.IndexOf(bannedClasses, id) >= 0;
    public bool Taken(int id) => Array.IndexOf(player0Classes, id) >= 0 ||
                                 Array.IndexOf(player1Classes, id) >= 0;

    public bool MoveSeat(int from, int to)
    {
        if (to < -1 || to > 1 || from == to || (to >= 0 && playerExists[to])) return false;
        if (from >= 0) playerExists[from] = false;
        if (to >= 0) playerExists[to] = true;
        step = 0;
        if (from >= 0) playerReady[from] = false;
        if (to >= 0) playerReady[to] = false;
        for (int i = 0; i < 4; i++) bannedClasses[i] = -1;
        for (int i = 0; i < 2; i++) player0Classes[i] = player1Classes[i] = -1;
        return true;
    }

    public bool Choose(int slot, ClassActionMessage action)
    {
        if (slot < 0 || slot != Turn || action.slotIndex != step ||
            action.actionType != (Banning ? "ban" : "pick") ||
            Banned(action.classId) || Taken(action.classId)) return false;
        if (Banning) bannedClasses[Array.IndexOf(bannedClasses, -1)] = action.classId;
        else Picks(slot)[Array.IndexOf(Picks(slot), -1)] = action.classId;
        step++;
        return true;
    }
}

[Serializable]
public class LobbyStateMessage
{
    public LobbyGameState gameState;
    public int currentPlayerSlot;
}

[Serializable]
public class ConnectionResultMessage
{
    public bool success;
    public string message;
    public int playerId;
}

[Serializable]
public class ReadyMessage
{
    public int playerId;
    public bool isReady;
}

[Serializable]
public class ChangeRoleMessage
{
    public int playerId;
    public string newRole;
    public int targetSlot;
}

[Serializable]
public class ClassActionMessage
{
    public int playerId;
    public string actionType;
    public int classId;
    public int slotIndex;
}

[Serializable]
public class StartGameMessage
{
    public string resumeKey;
    public int playerNumber;
    public int[] playerClasses = new int[2];
    public int[] opponentClasses = new int[2];
}

[Serializable]
public class GameActionMessage
{
    public string actionType;
    public string cardId;
    public string targetId;
    public string sacrificeCardId; // для обратной совместимости (не используется)
    public BoardPosition position;
    public BoardPosition fromPos;
    public BoardPosition toPos;
    public BoardPosition targetPosition;
    public string[] sacrificeIds; // НОВОЕ: массив ID жертв
}

[Serializable]
public class LobbyChatMessage
{
    public int sender;
    public string text;
}


