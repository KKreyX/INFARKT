using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections;

public sealed class SceneFade : MonoBehaviour
{
    static SceneFade current;
    string destination;
    public static bool Busy => current != null;

    public static void Go(string scene)
    {
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogError("Сцена отсутствует в сборке: " + scene);
            return;
        }
        if (current)
        {
            current.destination = scene;
            return;
        }
        var go = new GameObject("Scene veil", typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
        DontDestroyOnLoad(go);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        current = go.AddComponent<SceneFade>();
        current.destination = scene;
        current.StartCoroutine(current.Cross());
    }

    IEnumerator Cross()
    {
        var curtain = new GameObject("Deep water",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        var rect = curtain.rectTransform;
        rect.SetParent(transform,false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var tint = new Color(.008f,.026f,.04f,0);
        do
        {
            while(tint.a<1)
            {
                tint.a = Mathf.MoveTowards(tint.a,1,Time.unscaledDeltaTime/.34f);
                curtain.color=tint;
                yield return null;
            }
            string loading=destination;
            yield return SceneManager.LoadSceneAsync(loading);
            yield return null;
            while(tint.a>0 && loading==destination)
            {
                tint.a = Mathf.MoveTowards(tint.a,0,Mathf.Min(Time.unscaledDeltaTime,.05f)/.56f);
                curtain.color=tint;
                yield return null;
            }
        } while(tint.a>0);
        current=null;
        Destroy(gameObject);
    }
}
