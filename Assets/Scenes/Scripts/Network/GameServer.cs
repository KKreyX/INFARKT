using System;
using System.Collections.Generic;
#if !DEDICATED
using UnityEngine;
public partial class GameServer : MonoBehaviour
#else
public partial class GameServer
#endif
{
    [NonSerialized] public ServerGameState gameState;
#if UNITY_EDITOR && !DEDICATED
    internal LobbyGameState lobbyState = new LobbyGameState();
    internal readonly Dictionary<int,Card[]> classConfigs = new Dictionary<int,Card[]>();
    internal void DevKill(int side, BoardPosition pos)
    {
        var card=gameState.GetUnitAt(side,pos);
        if(card==null) return;
        gameState.RemoveUnit(side,pos);
        card.health=0;
        SendToEternalSleep(gameState.GetPlayer(side),card,card.cardType==CardType.K||card.cardType==CardType.T ? 4 : 3);
    }
#endif

#if DEDICATED || UNITY_EDITOR
    internal ServerGameState BuildGameState()
    {
        var state = new ServerGameState();
        var p1Deck = GenerateDeck(lobbyState.player0Classes);
        var p2Deck = GenerateDeck(lobbyState.player1Classes);
        ShuffleDeck(p1Deck); ShuffleDeck(p2Deck);

        state.player1.hand = DrawCards(p1Deck, 5);
        state.player2.hand = DrawCards(p2Deck, 5);
        state.player1.deck = p1Deck;
        state.player2.deck = p2Deck;
        state.player1.health = 30;
        state.player1.actionPoints = 5;
        state.player2.health = 30;
        state.player2.actionPoints = 5;
        state.currentPlayerId = 1;
        state.round = 0;
        return state;
    }

    private List<Card> GenerateDeck(int[] classIds)
    {
        var deck = new List<Card>();

        foreach (int classId in classIds)
            if (classConfigs.TryGetValue(classId, out var config))
                deck.AddRange(config);
        return deck;
    }

#endif
    // Both decks can be shuffled within the same clock tick on .NET Framework.
    private readonly System.Random shuffleRandom = new System.Random(Guid.NewGuid().GetHashCode());

    private void ShuffleDeck(List<Card> deck)
    {
        var rng = shuffleRandom;
        int n = deck.Count;
        while (n > 1) { n--; int k = rng.Next(n + 1); Card value = deck[k]; deck[k] = deck[n]; deck[n] = value; }
    }

    private List<Card> DrawCards(List<Card> deck, int count)
    {
        var drawn = new List<Card>();
        for (int i = 0; i < count && deck.Count > 0; i++)
        {
            drawn.Add(deck[0]);
            deck.RemoveAt(0);
        }
        return drawn;
    }


#if DEDICATED || UNITY_EDITOR
    internal void HandleGameAction(int playerId, GameActionMessage action)
    {
        if (gameState == null || gameState.Winner != 0 || action == null) return;
        if (playerId != gameState.currentPlayerId) return;

        var player = gameState.GetPlayer(playerId);
        if (player == null) return;

        reactionLog = "";
        bool success = false;

        var source = gameState.GetUnitAt(playerId, action.fromPos);
        var target = gameState.GetUnitAt(3-playerId, action.targetPosition);
        int hp = player.health, enemyHp = gameState.GetPlayer(3-playerId).health;
        switch (action.actionType)
        {
            case "PlaceUnit": success = HandlePlaceUnit(playerId, player, action); break;
            case "Skill": success = Activate(player,source,action); break;
            case "CastFromHand":
            case "Recast": success = Magic(player,action); break;
            case "SacrificeForSpecial": success = HandleSacrificeForSpecial(playerId, player, action); break;
            case "ReviveUnit": success = HandleReviveUnit(playerId, player, action); break;
            case "ResetHand": success = HandleResetHand(player); break;
            case "EndTurn": success = HandleEndTurn(playerId); break;
            case "Attack": success = HandleAttack(playerId, action); break;
            case "MoveUnit": success = HandleMoveUnit(playerId, action); break;
        }

        if (success)
        {
            if (action.actionType != "EndTurn" && action.actionType != "ResetHand")
                player.actedThisTurn = true;
            gameState.eventNumber++;
            gameState.eventPlayer = playerId;
            gameState.publicEvent = Describe(action, player, source, target, hp, enemyHp) + reactionLog;
#if DEDICATED
            Publish();
#endif
        }
    }

#endif
    // Only public information goes into the replicated description.
    private string Describe(GameActionMessage a, ServerGameState.PlayerState p, Card source, Card target, int hp, int enemyHp)
    {
        string NameOf(Card c) => !string.IsNullOrWhiteSpace(c.cardName) ? c.cardName :
            c.className + " " + (c.category == CardCategory.Spell ? "№" + (c.cardIndex+1) :
                c.cardType == CardType.Number ? c.baseValue.ToString() : c.cardType.ToString());
        string Strike(Card c, int damage, int armor) =>
            NameOf(c) + " -" + damage +
            (armor > 0 ? " (броня -"+armor+")" : "") + (c.health <= 0 ? " погиб" : "");
        int enemyLoss = enemyHp - gameState.GetPlayer(3-p.playerId).health;
        switch(a.actionType)
        {
            case "Skill": return source.specialAbilityName;
            case "PlaceUnit": return "Призыв: " + NameOf(gameState.GetUnitAt(p.playerId,a.position)) + " • " + a.position;
            case "ReviveUnit": return "Воскрешение: " + NameOf(gameState.GetUnitAt(p.playerId,a.position)) + " • " + a.position;
            case "MoveUnit": return NameOf(source) + ": " + a.fromPos + " › " + a.toPos;
            case "EndTurn": return "Конец хода";
            case "ResetHand": return "Сброс руки";
            case "SacrificeForSpecial": return "Принесены в жертву два юнита";
            case "Recast":
            case "CastFromHand":
                var spell = p.etherBook.Find(c => c.cardId == a.cardId);
                return spell == null ? "Активация арканы" : "Заклинание: " + NameOf(spell);
            case "Attack":
                if (target == null) return NameOf(source) + " атакует игрока: -" + enemyLoss;
                var h = gameState.lastCardHit;
                string result = NameOf(source) + " › " + Strike(target,h.damage,h.absorbed);
                if (enemyLoss > 0) result += ", игрок -" + enemyLoss;
                if (h.counterDamage >= 0) result += "\nКонтратака: " + Strike(source,h.counterDamage,h.counterAbsorbed);
                if (hp > p.health) result += ", игрок -" + (hp-p.health);
                return result;
            default: return "";
        }
    }

    private bool HandleResetHand(ServerGameState.PlayerState player)
    {
        if (!player.CanResetHand()) return false;

        var oldHand = player.hand;
        player.hand = DrawCards(player.deck, oldHand.Count);
        player.deck.AddRange(oldHand);
        ShuffleDeck(player.deck);
        player.hasResetHand = true;
        return true;
    }

    private bool HandlePlaceUnit(int playerId, ServerGameState.PlayerState player, GameActionMessage action)
    {
        var card = player.hand.Find(c => c.cardId == action.cardId);
        if (card == null) return false;

        if (card.category != CardCategory.Unit || (card.requiresSacrifice && !card.isSacrificePaid)) return false;
        int costToPay = card.isSacrificePaid ? 0 : card.actionPointCost;
        if (player.actionPoints < costToPay) return false;

        if (!gameState.IsSlotFree(playerId, action.position)) return false;
        
        if(card.blessed) Apply(card,StatusKind.Blessing,card,2);
        gameState.PlaceUnit(playerId, action.position, card);
        player.hand.Remove(card);
        player.actionPoints -= costToPay;
        return true;
    }

    private bool HandleSacrificeForSpecial(int playerId, ServerGameState.PlayerState player, GameActionMessage action)
    {
        var card = player.hand.Find(c => c.cardId == action.cardId);
        if (card == null || !card.requiresSacrifice || card.isSacrificePaid) return false;

        int apCost = card.sacrificeAPCost;
        if (player.actionPoints < apCost) return false;
        if (action.sacrificeIds == null || action.sacrificeIds.Length != 2) return false;

        Card normalSac = null;
        Card specialSac = null;

        foreach (string id in action.sacrificeIds)
        {
            Card unitOnBoard = null;
            foreach (var slot in gameState.board.slots)
                if (slot.ownerId == playerId && slot.card != null && slot.card.cardId == id) unitOnBoard = slot.card;
                
            Card unitInHand = player.hand.Find(c => c.cardId == id);
            Card found = unitOnBoard ?? unitInHand;
            
            // ФИКС: приносить в жертву можно только юнитов
            if (found == null || found.category != CardCategory.Unit) return false;

            if (found.cardType == CardType.Number) normalSac = found;
            else specialSac = found;
        }

        if (normalSac == null || specialSac == null || specialSac==card) return false;
        card.blessed = normalSac.power==Power.Blessing && normalSac.PassiveEnabled;

        foreach (string id in action.sacrificeIds)
        {
            bool removedFromBoard = false;
            foreach (var slot in gameState.board.slots)
            {
                if (slot.ownerId == playerId && slot.card != null && slot.card.cardId == id)
                {
                    gameState.RemoveUnit(playerId, slot.position);
                    SendToEternalSleep(player, slot.card, 5);
                    removedFromBoard = true;
                    break;
                }
            }
            if (!removedFromBoard)
            {
                var toRemove = player.hand.Find(c => c.cardId == id);
                if (toRemove != null) 
                {
                    player.hand.Remove(toRemove);
                    SendToEternalSleep(player, toRemove, 5);
                }
            }
        }

        player.actionPoints -= apCost;
        card.isSacrificePaid = true;
        return true;
    }

    private bool HandleReviveUnit(int playerId, ServerGameState.PlayerState player, GameActionMessage action)
    {
        var card = player.eternalSleep.Find(c => c.cardId == action.cardId);
        if (card == null || card.sleepTimer > 0) return false;

        int apCost = ServerGameState.RevivalCost(card);
        if (player.actionPoints < apCost) return false;
        if (!gameState.IsSlotFree(playerId, action.position)) return false;

        card.health = card.maxHealth;
        card.attack = card.maxAttack;
        card.ResetTurnFlags();
        card.sleepTickPlayer = 0;
        
        player.eternalSleep.Remove(card);
        gameState.PlaceUnit(playerId, action.position, card);
        player.actionPoints -= apCost;
        return true;
    }

    private void SendToEternalSleep(ServerGameState.PlayerState player, Card card, int turns)
    {
        CleanDeath(card);
        if (card.cardType == CardType.Number) return;
        card.sleepTimer = turns;
        card.sleepTickPlayer = gameState.currentPlayerId;
        if (!card.preserveArmorOnRevive) card.armorPhysical = 0;
        player.eternalSleep.Add(card);
    }

    private List<BoardPosition> GetValidAttackTargets(BoardPosition attackerPos, int attackerOwnerId)
    {
        var targets = new List<BoardPosition>();
        int enemyId = (attackerOwnerId == 1) ? 2 : 1;

        switch (attackerPos)
        {
            case BoardPosition.L:
                if (gameState.GetUnitAt(enemyId, BoardPosition.L) != null)
                    targets.Add(BoardPosition.L);
                else
                {
                    targets.Add(BoardPosition.None);
                    if (gameState.GetUnitAt(enemyId, BoardPosition.C) != null) targets.Add(BoardPosition.C);
                    if (gameState.GetUnitAt(enemyId, BoardPosition.S) != null) targets.Add(BoardPosition.S);
                }
                break;
            case BoardPosition.P:
                if (gameState.GetUnitAt(enemyId, BoardPosition.P) != null)
                    targets.Add(BoardPosition.P);
                else
                {
                    targets.Add(BoardPosition.None);
                    if (gameState.GetUnitAt(enemyId, BoardPosition.C) != null) targets.Add(BoardPosition.C);
                    if (gameState.GetUnitAt(enemyId, BoardPosition.G) != null) targets.Add(BoardPosition.G);
                }
                break;
            case BoardPosition.C:
                if (gameState.GetUnitAt(enemyId, BoardPosition.C) != null)
                    targets.Add(BoardPosition.C);
                else
                {
                    targets.Add(BoardPosition.None);
                    if (gameState.GetUnitAt(enemyId, BoardPosition.L) != null) targets.Add(BoardPosition.L);
                    if (gameState.GetUnitAt(enemyId, BoardPosition.P) != null) targets.Add(BoardPosition.P);
                    if (gameState.GetUnitAt(enemyId, BoardPosition.S) != null) targets.Add(BoardPosition.S);
                    if (gameState.GetUnitAt(enemyId, BoardPosition.G) != null) targets.Add(BoardPosition.G);
                }
                break;
            case BoardPosition.G:
                if (gameState.GetUnitAt(enemyId, BoardPosition.L) != null) targets.Add(BoardPosition.L);
                if (gameState.GetUnitAt(enemyId, BoardPosition.P) != null) targets.Add(BoardPosition.P);
                if (gameState.GetUnitAt(enemyId, BoardPosition.C) != null) targets.Add(BoardPosition.C);
                break;
            case BoardPosition.S:
                break;
        }
        return targets;
    }

    private bool HandleAttack(int playerId, GameActionMessage action, bool reaction=false)
    {
        var player = gameState.GetPlayer(playerId);
        if (player == null) return false;

        var attacker = gameState.GetUnitAt(playerId, action.fromPos);
        if (attacker == null || attacker.Stunned || (!reaction && attacker.hasAttackedThisTurn)) return false;
        if (!reaction && player.actionPoints < 1) return false;

        var validTargets = GetValidAttackTargets(action.fromPos, playerId);
        if (!validTargets.Contains(action.targetPosition)) return false;

        int enemyId = (playerId == 1) ? 2 : 1;
        var enemyPlayer = gameState.GetPlayer(enemyId);

        if (action.targetPosition == BoardPosition.None)
        {
            int playerDamage = Math.Max(0, attacker.attack);
            enemyPlayer.health -= playerDamage;
            if (enemyPlayer.health < 0) enemyPlayer.health = 0;

            player.actionPoints -= 1;
            attacker.hasAttackedThisTurn = true;
            player.attackedThisTurn = true;
            return true;
        }

        var targetUnit = gameState.GetUnitAt(enemyId, action.targetPosition);
        if (targetUnit == null) return false;

        int absorbed = Clamp(targetUnit.armorPhysical, 0, Math.Max(0, attacker.attack));
        int attackDamage = targetUnit.ReceiveHit(attacker.attack);
        int overkill = 0;
        bool targetDied = false;

        if (targetUnit.health <= 0)
        {
            overkill = -targetUnit.health;
            targetDied = true;
            targetUnit.health = 0;
        }

        gameState.lastCardHit = new ServerGameState.CardHit
        {
            sequence = (gameState.lastCardHit?.sequence ?? 0) + 1,
            targetOwner = enemyId,
            targetPosition = action.targetPosition,
            damage = attackDamage,
            absorbed = absorbed,
            attackerOwner = playerId,
            attackerPosition = action.fromPos,
            counterDamage = -1
        };

        if(!targetDied && attacker.power==Power.Penance && attacker.PassiveEnabled) Apply(targetUnit,StatusKind.Penance,attacker,attacker.duration);
        bool counterAttack = !reaction && !targetUnit.Stunned && (!targetDied || overkill < 2);
        if (counterAttack)
        {
            gameState.lastCardHit.counterAbsorbed = Clamp(attacker.armorPhysical, 0, Math.Max(0, targetUnit.attack));
            gameState.lastCardHit.counterDamage = attacker.ReceiveHit(targetUnit.attack);
            if (attacker.health < 0)
            {
                player.health = Math.Max(0, player.health + attacker.health);
                attacker.health = 0;
            }
        }

        if (targetDied)
        {
            enemyPlayer.health -= overkill;
            if (enemyPlayer.health < 0) enemyPlayer.health = 0;
            gameState.RemoveUnit(enemyId, action.targetPosition);
            int turns = (targetUnit.cardType == CardType.K || targetUnit.cardType == CardType.T) ? 4 : 3;
            SendToEternalSleep(enemyPlayer, targetUnit, turns);
        }

        if (attacker.health <= 0)
        {
            attacker.health = 0;
            gameState.RemoveUnit(playerId, action.fromPos);
            int turns = (attacker.cardType == CardType.K || attacker.cardType == CardType.T) ? 4 : 3;
            SendToEternalSleep(player, attacker, turns);
        }

        if(reaction) return true;
        player.actionPoints -= 1;
        attacker.hasAttackedThisTurn = true;
        player.attackedThisTurn = true;
        return true;
    }

    private bool HandleEndTurn(int playerId)
    {
        int nextPlayer = (gameState.currentPlayerId == 1) ? 2 : 1;
        TickPowers(nextPlayer);
        gameState.currentPlayerId = nextPlayer;

        if (nextPlayer == 1) gameState.round++;

        var next = gameState.GetPlayer(nextPlayer);
        if (next != null)
        {
            next.actionPoints = 5;
            next.AdvanceCooldowns();
            next.actedThisTurn = false;
            next.attackedThisTurn = false;
        }

        foreach (var slot in gameState.board.slots)
            if (slot.card != null)
                slot.card.hasAttackedThisTurn = false;

        if (gameState.round > 0 && next != null && next.deck.Count > 0)
        {
            var drawn = next.deck[0];
            next.deck.RemoveAt(0);
            next.hand.Add(drawn);
        }

        foreach (var p in new[] { gameState.player1, gameState.player2 })
        {
            foreach (var card in p.eternalSleep)
            {
                if (card.sleepTimer > 0 && card.sleepTickPlayer == nextPlayer) card.sleepTimer--;
            }
        }

        return true;
    }

    private bool HandleMoveUnit(int playerId, GameActionMessage action) =>
        gameState.TryMoveUnit(playerId, action.fromPos, action.toPos, action.cardId);

    private static int Clamp(int value, int min, int max) => Math.Min(max, Math.Max(min,value));
}
