using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using System.Collections.Generic;

internal sealed class BattleJournal
{
    readonly GameManager game;
    readonly Transform canvas;
    readonly int local;
    readonly List<string> entries = new List<string>();
    readonly TextMeshProUGUI[] rows = new TextMeshProUGUI[7];
    readonly RectTransform overlay;
    readonly TextMeshProUGUI pages;
    readonly Button older, newer;
    int page, sequence;
    public bool IsOpen => overlay.gameObject.activeSelf;

    public BattleJournal(GameManager manager, Transform parent, int player)
    {
        game = manager;
        canvas = parent;
        local = player;
        var open = MatchUI.Action(parent, "История", 668, 211, Open);
        open.GetComponent<RectTransform>().sizeDelta = new Vector2(148,52);
        open.image.color = new Color32(9,29,33,245);
        open.GetComponentInChildren<TMP_Text>().color = new Color32(187,221,213,255);
        overlay = MatchUI.Box(parent,"Battle journal",0,0,0,0,new Color32(1,6,9,175));
        overlay.anchorMin = Vector2.zero;
        overlay.anchorMax = Vector2.one;
        var panel = MatchUI.Box(overlay,"Ledger",0,0,1050,826,new Color32(9,23,27,254));
        MatchUI.Label(panel,"История действий",0,360,760,45);
        for(int i=0;i<rows.Length;i++)
        {
            var strip = MatchUI.Box(panel,"Entry",0,267-i*89,992,85,
                i%2==0 ? new Color32(22,44,47,255) : new Color32(15,35,39,255));
            var text = rows[i] = MatchUI.Label(strip,"",0,0,940,26);
            text.rectTransform.sizeDelta = new Vector2(940,81);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.enableAutoSizing = true;
            text.fontSizeMin = 16;
            text.fontSizeMax = 26;
        }
        older = MatchUI.Action(panel,"Раньше",-356,-356,()=>{page++; Render();});
        newer = MatchUI.Action(panel,"Позже",-90,-356,()=>{page--; Render();});
        pages = MatchUI.Label(panel,"",124,-356,160,24);
        MatchUI.Action(panel,"Закрыть",356,-356,Close);
        Close();
    }

    void Open()
    {
        page = 0;
        overlay.SetAsLastSibling();
        overlay.gameObject.SetActive(true);
        Render();
    }

    public void Close() => overlay.gameObject.SetActive(false);

    void Render()
    {
        int count = Mathf.Max(1,(entries.Count+rows.Length-1)/rows.Length);
        page = Mathf.Clamp(page,0,count-1);
        older.interactable = page+1<count;
        newer.interactable = page>0;
        pages.text = $"{page+1} / {count}";
        for(int i=0;i<rows.Length;i++)
        {
            int index = entries.Count-1-page*rows.Length-i;
            rows[i].text = index>=0 ? entries[index] : i==0 ? "Ходов пока нет" : "";
        }
    }

    public void Receive(ServerGameState before, ServerGameState now)
    {
        if(now.eventNumber > sequence)
        {
            sequence = now.eventNumber;
            var who = now.eventPlayer==local ? "<color=#88DCCC>Вы" : "<color=#FFA994>Соперник";
            entries.Add($"{sequence}    {who}</color>    {now.publicEvent}");
            if(IsOpen) Render();
        }
        foreach(var slot in game.boardManager.SlotViews)
        {
            var card = now.GetUnitAt(slot.ownerId,slot.position);
            var prior = before?.GetUnitAt(slot.ownerId,slot.position);
            if(card != null)
            {
                var view = slot.GetComponentInChildren<CardView>();
                if(view)
                {
                    var tag=view.transform.Find("State label")?.GetComponent<TMPro.TMP_Text>();
                    if(!tag)
                    {
                        tag=MatchUI.Label(view.transform,"",0,65,154,16);
                        tag.name="State label";
                    }
                    var lines=card.statuses.ConvertAll(x=>x.ToString());
                    if(card.currentCooldown>0) lines.Add("Навык · "+card.currentCooldown);
                    tag.text=lines.Count==0?"":"<mark=#07131DEE>"+string.Join("\n",lines.ToArray(),0,Mathf.Min(3,lines.Count))+"</mark>";
                    var shade = view.transform.Find("Spent");
                    if(!shade && card.hasAttackedThisTurn)
                    {
                        var rect = MatchUI.Box(view.transform,"Spent",0,0,0,0,new Color32(2,8,12,80));
                        rect.anchorMin = Vector2.zero;
                        rect.anchorMax = Vector2.one;
                        rect.GetComponent<Image>().raycastTarget = false;
                        shade = rect;
                    }
                    if(shade) shade.gameObject.SetActive(card.hasAttackedThisTurn);
                }
            }
            if(before==null) continue;
            if(card!=null && prior?.cardId==card.cardId && card.health>prior.health)
                slot.PlayHit(prior.health-card.health);
            if(prior!=null && card==null && !now.board.slots.Exists(s=>s.card.cardId==prior.cardId))
                game.StartCoroutine(Transition(slot,false,prior.cardType!=CardType.Number));
            if(card!=null && before.GetPlayer(slot.ownerId).eternalSleep.Exists(c=>c.cardId==card.cardId))
                game.StartCoroutine(Transition(slot,true,true));
        }
        if(before==null) return;
        for(int id=1;id<=2;id++)
        {
            int delta = now.GetPlayer(id).health-before.GetPlayer(id).health;
            if(delta!=0) game.StartCoroutine(Health(id==local ? game.playerHealthText : game.opponentHealthText,delta,id==local));
        }
    }

    IEnumerator Health(TMP_Text anchor,int delta,bool bottom)
    {
        var label = MatchUI.Label(canvas,delta>0 ? "+"+delta : delta.ToString(),0,0,180,59);
        label.fontStyle=FontStyles.Bold;
        label.fontMaterial=new Material(label.fontSharedMaterial);
        label.outlineWidth=.24f;
        label.transform.position = anchor.transform.position;
        var start = label.rectTransform.anchoredPosition;
        for(float t=0;t<1;t+=Time.unscaledDeltaTime/1.26f)
        {
            label.rectTransform.anchoredPosition = start + new Vector2(-85-45*t,(bottom?1:-1)*t*30);
            label.color = delta>0 ? new Color(.5f,1,.8f,1-t*t) : new Color(1,.35f,.3f,1-t*t);
            yield return null;
        }
        Object.Destroy(label.fontMaterial);
        Object.Destroy(label.gameObject);
    }

    IEnumerator Transition(BoardSlotView slot,bool revive,bool sleep)
    {
        if(!revive) yield return new WaitForSecondsRealtime(.18f);
        var origin = slot.transform.position;
        var destination = sleep ? game.boardManager.eternalSleepUI.player1Button.transform.position :
            origin + Vector3.up*90*canvas.lossyScale.y;
        var sparks = new Image[32];
        var flare=Resources.Load<Sprite>("SoulFlare");
        for(int i=0;i<sparks.Length;i++)
        {
            var r = MatchUI.Box(canvas,"Mist",0,0,60+i%5*11,70+i%4*18,Color.white);
            sparks[i] = r.GetComponent<Image>();
            sparks[i].sprite=flare;
            sparks[i].raycastTarget = false;
            r.localRotation = Quaternion.Euler(0,0,45);
        }
        for(float t=0;t<1;t+=Time.unscaledDeltaTime/1.16f)
        {
            for(int i=0;i<sparks.Length;i++)
            {
                float u = Mathf.Clamp01(t*1.5f-i*.016f);
                float k = revive ? 1-u : u;
                var drift = new Vector3(Mathf.Sin(i*4+u*5)*65,Mathf.Cos(i*7)*96+118*Mathf.Sin(k*Mathf.PI),0);
                sparks[i].transform.position = Vector3.Lerp(origin,destination,k)+drift*canvas.lossyScale.y*(1-k);
                var color = revive ? new Color(.45f,1,.85f) : new Color(.8f,.88f,1);
                color.a = Mathf.Sin(u*Mathf.PI);
                sparks[i].color = color;
            }
            yield return null;
        }
        foreach(var spark in sparks) Object.Destroy(spark.gameObject);
    }
}
