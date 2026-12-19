using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

// Brew&Burn popup presentation builder. Visual-only: gameplay/network actions are intentionally unbound.
public static class PopupUIBuilder
{
    private const string Root = "Assets/PopupUI_Work";
    private const string Prefabs = Root + "/Prefabs";
    private const string Scenes = Root + "/Scenes";
    private const string SpriteRoot = "Assets/BrewBurnVintage/Sprites/";

    private static readonly Color Ink = Hex("30271F");
    private static readonly Color Wood = Hex("59432F");
    private static readonly Color Paper = Hex("D8C5A3");
    private static readonly Color PaperLight = Hex("E8D9BD");
    private static readonly Color Brass = Hex("C18A43");
    private static readonly Color Muted = Hex("A99A82");
    private static Font cachedFont;

    private sealed class PopupSpec
    {
        public string id, title, body;
        public string[] buttons;
        public string[] fields;
        public bool shortPopup;
        public PopupSpec(string id, string title, string body, bool shortPopup, params string[] buttons)
        { this.id=id; this.title=title; this.body=body; this.shortPopup=shortPopup; this.buttons=buttons; this.fields=new string[0]; }
        public PopupSpec(string id, string title, string body, string[] fields, params string[] buttons)
        { this.id=id; this.title=title; this.body=body; this.shortPopup=false; this.buttons=buttons; this.fields=fields; }
    }

    // Wording and categories below follow the supplied UI/UX specification.
    private static readonly PopupSpec[] Specs = {
        new PopupSpec("Popup_HostLeaves", "방장 퇴장",
            "방장이 퇴장하여 섬이 저장되고 로비로 이동합니다.\n다음 접속 시 대기실에서 다시 시작합니다.", false, "확인"),
        new PopupSpec("Popup_DuplicateIsland", "섬 접속 안내",
            "다른 곳에서 이 섬이 열려 있습니다.", true, "확인"),
        new PopupSpec("Popup_LoadFailure", "출발 오류",
            "출발 중 로딩에 실패했습니다. 저장된 참가자 명단 기준으로 섬에 복귀합니다.", true, "확인"),
        new PopupSpec("Popup_DeleteIsland", "섬 삭제 확인",
            "정말 섬을 없애시겠습니까?\n삭제하면 되돌릴 수 없습니다.", false, "취소", "삭제"),
        new PopupSpec("Popup_SinglePlayerDown", "기절!",
            "소지한 재료를 모두 잃었습니다.\n장비는 유지됩니다.", false, "확인"),
        new PopupSpec("Popup_TeamDownRollback", "전원 기절",
            "모든 생존자가 쓰러졌습니다.\n해당 일차의 시작 시점으로 되돌아갑니다.", false, "확인"),
        new PopupSpec("Popup_RollbackComplete", "롤백 후 재시작",
            "일차가 롤백되었습니다.", false, "확인"),
        new PopupSpec("Popup_UnsavedChanges", "변경 사항",
            "변경 사항을 저장하지 않고 나갈까요?", false, "아니오", "예"),
        new PopupSpec("Popup_ApplyChangesBeforeTabSwitch", "변경 사항 적용", "바꾼 값을 적용할까요?", false, "적용 안 함", "적용"),
        new PopupSpec("Popup_PasswordChange", "비밀번호 변경", "현재 비밀번호와 새 비밀번호를 입력하세요.", new[]{"현재 비밀번호","새 비밀번호","새 비밀번호 확인"}, "취소", "변경"),
        new PopupSpec("Popup_DeleteAccount", "계정 삭제", "계정을 삭제할까요?\n삭제하면 되돌릴 수 없습니다.\n비밀번호를 다시 입력하세요.", new[]{"비밀번호 다시 입력"}, "취소", "삭제"),
        new PopupSpec("Popup_CurrentPasswordIncorrect", "비밀번호 확인", "현재 비밀번호가 맞지 않습니다.", true, "확인"),
        new PopupSpec("Popup_AccountDeleted", "계정 삭제 완료", "계정이 삭제되었습니다.", true, "확인")
    };

    [MenuItem("BrewBurn UI/Build Popup UI Work (Scene + Prefabs)")]
    public static void Build()
    {
        EnsureFolder("Assets/PopupUI_Work");
        EnsureFolder(Prefabs);
        EnsureFolder(Scenes);

        foreach (PopupSpec spec in Specs)
        {
            GameObject root = CreatePopup(spec);
            PrefabUtility.SaveAsPrefabAsset(root, Prefabs + "/" + spec.id + ".prefab");
            Object.DestroyImmediate(root);
        }

        BuildScene();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Popup UI", "팝업 프리팹과 미리보기 씬을 생성했습니다.\nAssets/PopupUI_Work 폴더를 확인하세요.", "확인");
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\','/');
        string name = Path.GetFileName(path);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }

    private static GameObject CreatePopup(PopupSpec spec)
    {
        Vector2 size = spec.shortPopup ? new Vector2(560, 290) : new Vector2(760, (spec.fields.Length > 0 ? 520 : 440));
        GameObject root = new GameObject(spec.id, typeof(RectTransform));
        RectTransform rootRT = root.GetComponent<RectTransform>();
        rootRT.anchorMin = rootRT.anchorMax = new Vector2(.5f,.5f);
        rootRT.pivot = new Vector2(.5f,.5f);
        rootRT.sizeDelta = new Vector2(1920,1080);

        GameObject dim = UI("Dim", root.transform, new Vector2(1920,1080), Vector2.zero);
        RectTransform dimRT = dim.GetComponent<RectTransform>();
        dimRT.anchorMin = Vector2.zero; dimRT.anchorMax = Vector2.one;
        dimRT.offsetMin = Vector2.zero; dimRT.offsetMax = Vector2.zero;
        Image dimImage = dim.AddComponent<Image>(); dimImage.color = new Color(0,0,0,.58f);

        GameObject panel = UI("Panel", root.transform, size, Vector2.zero);
        Image panelImage = panel.AddComponent<Image>();
        Sprite paper = LoadSprite("Panels/Paper_Wide.png");
        panelImage.sprite = paper; panelImage.type = paper ? Image.Type.Sliced : Image.Type.Simple;
        panelImage.color = paper ? Color.white : Paper;
        Outline outline = panel.AddComponent<Outline>(); outline.effectColor = Brass; outline.effectDistance = new Vector2(2,-2);

        float headerH = spec.shortPopup ? 66 : 82;
        GameObject header = UI("Header", panel.transform, new Vector2(size.x,headerH), new Vector2(0,size.y/2-headerH/2));
        header.AddComponent<Image>().color = Wood;
        Text title = MakeText("Title", header.transform, spec.title, spec.shortPopup ? 27 : 31, PaperLight, TextAnchor.MiddleCenter, FontStyle.Bold);
        Stretch(title.rectTransform, 20, 6, 20, 6);

        GameObject divider = UI("Header_Divider", panel.transform, new Vector2(size.x-70,3), new Vector2(0,size.y/2-headerH-5));
        divider.AddComponent<Image>().color = Brass;

        float bodyTop = size.y/2-headerH-24;
        float buttonZone = spec.shortPopup ? 82 : 104;
        Text body = MakeText("Description", panel.transform, spec.body, spec.shortPopup ? 22 : 24, Ink, TextAnchor.MiddleCenter, FontStyle.Normal);
        if (spec.fields.Length > 0)
        {
            body.rectTransform.anchorMin = new Vector2(.10f, .76f);
            body.rectTransform.anchorMax = new Vector2(.90f, .88f);
            body.rectTransform.offsetMin = Vector2.zero; body.rectTransform.offsetMax = Vector2.zero;
            float[] ys = spec.fields.Length == 3 ? new float[]{55, -15, -85} : new float[]{-35};
            for (int i=0;i<spec.fields.Length;i++) CreateInputField(panel.transform, spec.fields[i], ys[i]);
        }
        else
        {
            body.rectTransform.anchorMin = new Vector2(.09f, .25f);
            body.rectTransform.anchorMax = new Vector2(.91f, .79f);
            body.rectTransform.offsetMin = Vector2.zero; body.rectTransform.offsetMax = Vector2.zero;
        }
        body.horizontalOverflow = HorizontalWrapMode.Wrap;
        body.verticalOverflow = VerticalWrapMode.Overflow;

        GameObject buttons = UI("Buttons", panel.transform, new Vector2(size.x-60,buttonZone), new Vector2(0,-size.y/2+buttonZone/2+18));
        int count = spec.buttons.Length;
        float bw = count == 1 ? 230 : 210;
        float gap = 22;
        float total = count*bw + (count-1)*gap;
        float start = -total/2 + bw/2;
        for (int i=0;i<count;i++)
        {
            GameObject b = UI("Button_"+(i+1), buttons.transform, new Vector2(bw,60), new Vector2(start+i*(bw+gap),0));
            Image bi = b.AddComponent<Image>();
            bool primary = i == count-1;
            Sprite buttonSprite = LoadSprite(primary ? "Controls/BTN_Primary_Normal.png" : "Controls/BTN_Secondary_Normal.png");
            bi.sprite = buttonSprite;
            bi.type = buttonSprite ? Image.Type.Sliced : Image.Type.Simple;
            bi.color = buttonSprite ? Color.white : (primary ? Brass : Wood);
            Button btn = b.AddComponent<Button>(); btn.targetGraphic = bi;
            ColorBlock cb = btn.colors; cb.normalColor=Color.white; cb.highlightedColor=Hex("F3E5C8"); cb.pressedColor=Hex("C6A77B"); cb.disabledColor=Muted; btn.colors=cb;
            Text label = MakeText("Label", b.transform, spec.buttons[i], 21, PaperLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            Stretch(label.rectTransform, 4, 2, 4, 2);
        }
        return root;
    }


    private static void CreateInputField(Transform parent, string placeholder, float y)
    {
        GameObject go=UI("Input_"+placeholder, parent, new Vector2(480,48), new Vector2(0,y));
        Image bg=go.AddComponent<Image>();
        Sprite fieldSprite=LoadSprite("Controls/UI_Field.png");
        bg.sprite=fieldSprite; bg.type=fieldSprite?Image.Type.Sliced:Image.Type.Simple; bg.color=fieldSprite?Color.white:PaperLight;
        InputField input=go.AddComponent<InputField>(); input.targetGraphic=bg; input.contentType=InputField.ContentType.Password;
        Text value=MakeText("Text",go.transform,"",19,Ink,TextAnchor.MiddleLeft,FontStyle.Normal);
        Stretch(value.rectTransform,14,4,14,4); input.textComponent=value;
        Text hint=MakeText("Placeholder",go.transform,placeholder,18,Muted,TextAnchor.MiddleLeft,FontStyle.Italic);
        Stretch(hint.rectTransform,14,4,14,4); input.placeholder=hint;
    }

    private static void BuildScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        GameObject canvasGO = new GameObject("Canvas_PopupPreview", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasGO.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920,1080); scaler.matchWidthOrHeight=.5f;

        GameObject bg = UI("Preview_Background", canvasGO.transform, new Vector2(1920,1080), Vector2.zero);
        RectTransform bgRT=bg.GetComponent<RectTransform>(); bgRT.anchorMin=Vector2.zero; bgRT.anchorMax=Vector2.one; bgRT.offsetMin=Vector2.zero; bgRT.offsetMax=Vector2.zero;
        bg.AddComponent<Image>().color = Hex("252B29");
        Text heading = MakeText("Preview_Title", bg.transform, "BREWBURN  /  POPUP UI WORKSPACE", 27, PaperLight, TextAnchor.MiddleLeft, FontStyle.Bold);
        heading.rectTransform.anchorMin=new Vector2(.05f,.91f); heading.rectTransform.anchorMax=new Vector2(.95f,.98f); heading.rectTransform.offsetMin=Vector2.zero; heading.rectTransform.offsetMax=Vector2.zero;
        Text note = MakeText("Preview_Note", bg.transform, "각 Popup_Preview 오브젝트를 선택해 활성화하면 개별 팝업을 확인할 수 있습니다. 버튼의 게임 기능은 연결하지 않은 시각 시안입니다.", 17, Muted, TextAnchor.MiddleLeft, FontStyle.Normal);
        note.rectTransform.anchorMin=new Vector2(.05f,.84f); note.rectTransform.anchorMax=new Vector2(.95f,.91f); note.rectTransform.offsetMin=Vector2.zero; note.rectTransform.offsetMax=Vector2.zero;

        bool first=true;
        foreach (PopupSpec spec in Specs)
        {
            GameObject prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs+"/"+spec.id+".prefab");
            if (!prefab) continue;
            GameObject instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            instance.name="Popup_Preview_"+spec.id.Replace("Popup_","");
            instance.GetComponent<RectTransform>().anchoredPosition=Vector2.zero;
            instance.SetActive(first); first=false;
        }
        EditorSceneManager.SaveScene(scene, Scenes+"/Popup_UI_Work.unity");
    }

    private static GameObject UI(string name, Transform parent, Vector2 size, Vector2 pos)
    {
        GameObject go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent,false);
        RectTransform rt=go.GetComponent<RectTransform>();
        rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f); rt.pivot=new Vector2(.5f,.5f); rt.sizeDelta=size; rt.anchoredPosition=pos;
        return go;
    }

    private static Text MakeText(string name, Transform parent, string value, int size, Color color, TextAnchor anchor, FontStyle style)
    {
        GameObject go=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(Text)); go.transform.SetParent(parent,false);
        Text t=go.GetComponent<Text>(); t.text=value; t.font=GetFont(); t.fontSize=size; t.color=color; t.alignment=anchor; t.fontStyle=style; t.raycastTarget=false;
        return t;
    }

    private static Font GetFont()
    {
        if (cachedFont) return cachedFont;
        cachedFont=Font.CreateDynamicFontFromOSFont(new[]{"Malgun Gothic","맑은 고딕","Apple SD Gothic Neo","Arial"},24);
        if (!cachedFont) cachedFont=Resources.GetBuiltinResource<Font>("Arial.ttf");
        return cachedFont;
    }

    private static Sprite LoadSprite(string relative)
    {
        string path=SpriteRoot+relative;
        Sprite sprite=AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (!sprite) Debug.LogWarning("[PopupUIBuilder] Sprite not found or not imported as Sprite: "+path);
        return sprite;
    }

    private static void Stretch(RectTransform rt,float l,float b,float r,float t)
    { rt.anchorMin=Vector2.zero; rt.anchorMax=Vector2.one; rt.offsetMin=new Vector2(l,b); rt.offsetMax=new Vector2(-r,-t); }

    private static Color Hex(string value)
    { Color c; ColorUtility.TryParseHtmlString(value.StartsWith("#")?value:"#"+value,out c); return c; }
}
