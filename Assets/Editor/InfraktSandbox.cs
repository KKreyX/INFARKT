using UnityEditor;
using UnityEngine;
using System.Linq;

public class InfraktSandbox : EditorWindow
{
    [MenuItem("Tools/Infrakt/Песочница")]
    static void Open() => GetWindow<InfraktSandbox>("Песочница");
    int[] picks={0,1,2,3};
    int group,index;
    BoardPosition pos=BoardPosition.C;
    Vector2 scroll;
    void OnInspectorUpdate() => Repaint();
    void OnGUI()
    {
        var client=GameClient.Instance;
        if(!Application.isPlaying || !client || !client.CanStartSandbox)
        {
            EditorGUILayout.HelpBox("Запустите MainMenu в Play Mode. Песочница работает без сетевого подключения.",MessageType.Info);
            return;
        }
        var configs=CardLibrary.Instance.classConfigs.Where(c=>c).ToArray();
        if(configs.Length<4) return;
        string[] names=configs.Select(c=>c.className).ToArray();
        if(GUILayout.Button("Ищущие · выбрать для теста"))
        {
            group=System.Array.FindIndex(configs,c=>c.className=="Ищущие");
            if(group<0) group=0;
            index=0;
            if(!client.SandboxActive)
                picks=new[]{group}.Concat(Enumerable.Range(0,configs.Length).Where(i=>i!=group).Take(3)).ToArray();
        }
        scroll=EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("Колоды",EditorStyles.boldLabel);
        for(int i=0;i<4;i++) picks[i]=EditorGUILayout.Popup($"Игрок {1+i/2} • класс {1+i%2}",picks[i],names);
        bool distinct=picks.Distinct().Count()==4;
        if(!distinct) EditorGUILayout.HelpBox("Выберите четыре разных класса.",MessageType.Warning);
        using(new EditorGUI.DisabledScope(!distinct))
            if(GUILayout.Button(client.SandboxActive?"Начать заново":"Начать бой"))
            {
                client.BeginSandbox(picks.Select(i=>configs[i].classId).ToArray());
                GUIUtility.ExitGUI();
            }
        if(client.SandboxActive)
        {
            var state=client.SandboxState;
            int id=client.SandboxSide;
            var player=state.GetPlayer(id);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Управление • Игрок "+id,EditorStyles.boldLabel);
            if(GUILayout.Button("Сменить сторону без отсчёта хода")){client.SwitchSandbox(3-id);GUIUtility.ExitGUI();}
            EditorGUI.BeginChangeCheck();
            player.health=EditorGUILayout.IntSlider("Здоровье",player.health,1,100);
            player.actionPoints=EditorGUILayout.IntSlider("Очки действия",player.actionPoints,0,50);
            client.UnlimitedPoints=EditorGUILayout.Toggle("Не тратить ОД",client.UnlimitedPoints);
            if(EditorGUI.EndChangeCheck())
            {
                if(client.UnlimitedPoints) player.actionPoints=50;
                client.RefreshSandbox();
            }
            if(GUILayout.Button("Сбросить таймеры и восстановить действия"))
            {
                foreach(var c in player.etherBook.Concat(player.arcanum)){c.currentCooldown=0;c.isArmed=false;}
                foreach(var c in player.eternalSleep)c.sleepTimer=0;
                foreach(var slot in state.board.slots)if(slot.ownerId==id)slot.card.ResetTurnFlags();
                player.actionPoints=client.UnlimitedPoints?50:5;
                client.RefreshSandbox();
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Выдача карт",EditorStyles.boldLabel);
            group=EditorGUILayout.Popup("Класс",group,names);
            var cards=configs[group].GenerateAllCards();
            index=EditorGUILayout.Popup("Карта",index,cards.Select(c=>$"{c.baseValue} • {c.cardName} {(c.isArcane?"Аркана":c.category.ToString())}").ToArray());
            var selected=cards[index];
            if(GUILayout.Button("Добавить в руку"))
            {
                selected.cardId=System.Guid.NewGuid().ToString("N");
                player.hand.Add(selected);
                client.RefreshSandbox();
            }
            pos=(BoardPosition)EditorGUILayout.EnumPopup("Позиция",pos);
            var unit=state.GetUnitAt(id,pos);
            using(new EditorGUI.DisabledScope(pos==BoardPosition.None || unit!=null || selected.category!=CardCategory.Unit))
                if(GUILayout.Button("Поставить на свободную позицию"))
                {
                    selected.cardId=System.Guid.NewGuid().ToString("N");
                    state.PlaceUnit(id,pos,selected);
                    client.RefreshSandbox();
                }
            if(unit!=null)
            {
                EditorGUI.BeginChangeCheck();
                unit.health=EditorGUILayout.IntSlider("Здоровье юнита",unit.health,1,100);
                unit.attack=EditorGUILayout.IntSlider("Атака",unit.attack,0,50);
                unit.armorPhysical=EditorGUILayout.IntSlider("Броня",unit.armorPhysical,-20,20);
                if(EditorGUI.EndChangeCheck()) client.RefreshSandbox();
                if(GUILayout.Button("Убить юнита"))client.KillSandbox(pos);
            }
            if(GUILayout.Button("Очистить обе стороны поля")){state.board.slots.Clear();client.RefreshSandbox();}
            if(GUILayout.Button("В главное меню")){client.ExitSandbox();GUIUtility.ExitGUI();}
        }
        EditorGUILayout.EndScrollView();
    }
}
