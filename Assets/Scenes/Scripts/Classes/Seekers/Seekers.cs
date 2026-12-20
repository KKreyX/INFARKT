using System;

public enum Power { None, Blessing, Penance, Sanctuary, Punishment, Stigmata, Silence, Shackles, Seal, Sight, Inquisition, Anathema }
public enum StatusKind { Blessing, Penance, Sanctuary, Punishment, Stigmata, Shackles, Stun }

[Serializable]
public class UnitStatus
{
    public StatusKind kind;
    public string source;
    public int turns, tickSide;
    public override string ToString() =>
        new[]{"Благословение","Епитимья +1 ОД","Неприкосновенность","Наказание","Стигмы","Путы","Оглушение"}[(int)kind]+" · "+turns;
}

public partial class GameServer
{
    string reactionLog;
    void Apply(Card victim,StatusKind kind,Card source,int turns)
    {
        if(kind!=StatusKind.Penance)
            victim.statuses.RemoveAll(x=>x.kind==kind && x.source==source.cardId);
        victim.statuses.Add(new UnitStatus{kind=kind,source=source.cardId,
            turns=Math.Max(1,turns),tickSide=gameState.currentPlayerId});
    }

    void TickPowers(int side)
    {
        var ending=gameState.GetPlayer(3-side);
        ending.sight=false;
        if(ending.silence>0) ending.silence--;
        if(ending.sealedArcana>0) ending.sealedArcana--;
        foreach(var slot in gameState.board.slots)
        {
            var c=slot.card;
            c.statuses.RemoveAll(x=>x.tickSide==side && --x.turns<=0);
            if(slot.ownerId==side && c.currentCooldown>0) c.currentCooldown--;
        }
    }

    void CleanDeath(Card card)
    {
        card.statuses.Clear();
        card.blessed=false;
        card.currentCooldown=0;
        foreach(var slot in gameState.board.slots)
            slot.card.statuses.RemoveAll(x=>x.kind==StatusKind.Punishment && x.source==card.cardId);
        foreach(var p in new[]{gameState.player1,gameState.player2})
            foreach(var trap in p.arcanum)
                if(trap.isArmed && trap.markedId==card.cardId) p.ResolveArcana(trap.cardId);
    }

    Card Target(string id) => gameState.board.slots.Find(x=>x.card.cardId==id)?.card;
    bool Magic(ServerGameState.PlayerState p,GameActionMessage a)
    {
        bool hand=a.actionType=="CastFromHand";
        Card c=hand?p.hand.Find(x=>x.cardId==a.cardId):
            p.etherBook.Find(x=>x.cardId==a.cardId)??p.arcanum.Find(x=>x.cardId==a.cardId);
        Card t=Target(a.targetId);
        if(c==null || (c.NeedsTarget && !c.Allows(t,p.playerId)) || !p.Cast(a.cardId,hand)) return false;
        if(c.isArcane){ c.markedId=c.NeedsTarget?t.cardId:null; return true; }
        var enemy=gameState.GetPlayer(3-p.playerId);
        var block=enemy.arcanum.Find(x=>x.isArmed && x.power==Power.Anathema);
        if(p.silence>0 || (enemy.sealedArcana==0 && block!=null && enemy.ResolveArcana(block.cardId)))
        {
            reactionLog=" · заблокировано";
            return true;
        }
        switch(c.power)
        {
            case Power.Shackles: Apply(t,StatusKind.Shackles,c,c.duration); break;
            case Power.Seal: enemy.sealedArcana=c.duration; break;
            case Power.Sight: p.sight=true; break;
        }
        return true;
    }

    bool Activate(ServerGameState.PlayerState p,Card c,GameActionMessage a)
    {
        if(c==null || c.cardId!=a.cardId || c.abilityType!=AbilityType.Active || c.Stunned ||
           c.currentCooldown>0 || c.SkillCost<0 || c.SkillCost>p.actionPoints) return false;
        var t=Target(a.targetId);
        if(c.NeedsTarget && !c.Allows(t,p.playerId)) return false;
        var enemy=gameState.GetPlayer(3-p.playerId);
        p.actionPoints-=c.SkillCost;
        c.currentCooldown=Math.Max(1,c.cooldown);
        // Commit the declared action before reactions. No upgraded interrupts yet.
        switch(c.power)
        {
            case Power.Sanctuary: Apply(t,StatusKind.Sanctuary,c,c.duration); break;
            case Power.Stigmata: Apply(t,StatusKind.Stigmata,c,c.duration); break;
            case Power.Punishment: Apply(t,StatusKind.Punishment,c,c.duration); break;
            case Power.Silence: enemy.silence=c.duration; break;
        }
        var trap=enemy.arcanum.Find(x=>x.power==Power.Inquisition && x.isArmed && x.markedId==c.cardId);
        if(enemy.sealedArcana==0 && trap!=null && enemy.ResolveArcana(trap.cardId))
        {
            Apply(c,StatusKind.Stun,trap,trap.duration);
            reactionLog+=" · оглушение";
        }
        foreach(var mark in c.statuses.FindAll(x=>x.kind==StatusKind.Stigmata))
        {
            reactionLog+=" · Стигмы −"+c.ReceiveHit(2);
            if(c.health<=0)
            {
                gameState.RemoveUnit(p.playerId,a.fromPos);
                c.health=0;
                SendToEternalSleep(p,c,c.cardType==CardType.K || c.cardType==CardType.T?4:3);
                return true;
            }
        }
        foreach(var mark in c.statuses.FindAll(x=>x.kind==StatusKind.Punishment))
        {
            var joker=gameState.board.slots.Find(x=>x.ownerId==enemy.playerId && x.card.cardId==mark.source);
            if(joker!=null && HandleAttack(enemy.playerId,new GameActionMessage{fromPos=joker.position,targetPosition=a.fromPos},true))
            {
                c.statuses.Remove(mark);
                reactionLog+=" · Наказание";
                if(c.health<=0) break;
            }
        }
        return true;
    }
}
