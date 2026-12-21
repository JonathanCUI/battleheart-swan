using UnityEngine;
using UnityEngine.UI;

namespace Battleheart
{
    // The illustrations and navigation share the approved 1600 x 960 layout.
    internal sealed class CampGuide : TablePanel
    {
        // Survives scene reloads and headset sleep, but not a new game launch.
        static bool shownThisLaunch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForLaunch() => shownThisLaunch=false;

        const int Back=3, Next=4;
        const float Row=-347f, BackX=-300f, DotsX=-105f, NextX=201f;
        const float EnterTime=.26f, TurnTime=.16f, ExitTime=.18f;

        readonly Texture2D[] pages=new Texture2D[3];
        Texture2D navigation, captions;
        RawImage[] artwork;
        RawImage textArea, caption, back, dots, next;
        Font stationFont;
        bool stationGuide;
        Rect originalTextUV;
        CanvasGroup group;
        float age, turn, exit;
        internal int Index { get; private set; }
        internal override bool Interactive => !closing && age>=EnterTime && turn<=0;
        internal bool Finished => closing && exit>=ExitTime;

        internal static CampGuide TryShow(Transform board)
        {
            if (shownThisLaunch) return null;
            var root=(RectTransform)CampArt.Plane(board,"Camp guide",18.2f/1600f);
            root.sizeDelta=new Vector2(1600,960);
            // Stay attached to the tabletop when players look around or recenter.
            root.localPosition=new Vector3(-1.78f,8.42f,3.55f);
            root.localRotation=Quaternion.Euler(16.7f,0,0);
            var guide=root.gameObject.AddComponent<CampGuide>();
            if (guide.Prepare())
            {
                shownThisLaunch=true;
                Debug.Log($"BATTLEHEART_GUIDE_OPEN page={guide.Index+1} captions={guide.caption && guide.caption.enabled}");
                return guide;
            }
            Debug.LogWarning("Camp guide artwork unavailable. Opening the difficulty menu.");
            root.gameObject.SetActive(false);
            Destroy(root.gameObject);
            return null;
        }

        bool Prepare()
        {
            navigation=Resources.Load<Texture2D>("CampGuide/Navigation");
            if (!navigation) return false;
            if (SwanPointer.StationMode)
            {
                PrepareStationGuide();
                return true;
            }
            pages[0]=Resources.Load<Texture2D>("CampGuide/Orders");
            pages[1]=Resources.Load<Texture2D>("CampGuide/Skills");
            pages[2]=Resources.Load<Texture2D>("CampGuide/Spells");
            if (!pages[0] || !pages[1] || !pages[2]) return false;

            group=gameObject.AddComponent<CanvasGroup>();
            group.alpha=0;
            // Omit the baked-in text under the new labels, even during fades.
            // These regions share one texture and use the 1600 x 960 layout.
            textArea=Region(240,232,1120,59);
            originalTextUV=textArea.uvRect;
            artwork=new[] {
                Region(0,0,1600,232),
                Region(0,232,240,59), textArea, Region(1360,232,240,59),
                Region(0,291,1600,669)
            };
            captions=Resources.Load<Texture2D>("CampGuide/Captions");
            if (captions)
            {
                caption=Image("Near and gaze controls",0,214.4f,1382.4f,102.4f);
                caption.texture=captions;
            }
            back=Image("Skip or previous",BackX,Row,192,128);
            dots=Image("Page indicators",DotsX,Row,224,128);
            next=Image("Next or enter camp",NextX,Row,384,128);
            ShowPage(0);
            return true;
        }

        // Reuse the camp frame and enter button, without the baked-in hand and gaze instructions.
        void PrepareStationGuide()
        {
            stationGuide=true;
            transform.localPosition=new Vector3(0,8,-4);
            transform.localRotation=Quaternion.Euler(13,0,0);
            group=gameObject.AddComponent<CanvasGroup>();
            group.alpha=0;
            // The central field between the crest and lower leaves spans roughly
            // y=245..515 on the atlas. Keep the button below that field.
            CampArt.Picture(transform,"Camp frame",CampArt.UV(0,0,1280,720),0,50,2240,1260);
            stationFont=Font.CreateDynamicFontFromOSFont(
                new[] { "Noto Sans CJK SC", "Noto Sans SC", "Droid Sans Fallback",
                        "PingFang SC", "Microsoft YaHei" }, 50);
            bool chinese=stationFont && stationFont.HasCharacter('棋') && stationFont.HasCharacter('捏');
            var font=chinese ? stationFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var gold=new Color(1f,.91f,.66f);
            var mint=new Color(.68f,1f,.87f);
            void Line(float y, string zh, string en, Color tint, bool title=false)
            {
                var label=new GameObject("Station controls",typeof(RectTransform),typeof(Text)).GetComponent<Text>();
                label.rectTransform.SetParent(transform,false);
                label.rectTransform.sizeDelta=title ? new Vector2(700,68) : new Vector2(888,56);
                label.rectTransform.anchoredPosition=new Vector2(0,y);
                label.font=font;
                label.fontSize=title ? 54 : 46;
                label.resizeTextForBestFit=true;
                label.resizeTextMinSize=32;
                label.resizeTextMaxSize=label.fontSize;
                label.alignment=TextAnchor.MiddleCenter;
                label.color=tint;
                label.text=chinese ? zh : en;
                label.raycastTarget=false;
            }
            Line(188,"指挥英雄","Command your heroes",gold,true);
            Line(116,"举起一只手，张开瞄准，捏合拖动后松开","Raise an open hand to aim. Pinch, drag and release.",Color.white);
            Line(56,"或用主机瞄准英雄，按住确认键拖至目标","Or aim at a hero and hold Select to drag.",Color.white);
            Line(-4,"也可先点英雄或法术，再点目标","Or tap a hero or spell, then tap a target.",Color.white);
            Line(-75,"X 取消    双击 O 校准射线","X to cancel. Double-tap O to align the ray.",mint);
            Line(-133,"上键重置棋盘    左右键缩放","Up resets the board. Left and Right zoom.",mint);
            Line(-191,"下键切换自动手势与仅主机模式","Down switches between auto and controller only.",mint);
            next=Image("Enter camp",0,Row,460,153);
            next.uvRect=Tile(0,384,2);
        }

        RawImage Region(float x,float y,float width,float height)
        {
            var part=Image("Instructions",x+width/2-800,480-y-height/2,width,height);
            part.uvRect=new Rect(x/1600,1-(y+height)/960,width/1600,height/960);
            return part;
        }

        RawImage Image(string label,float x,float y,float width,float height)
        {
            var image=new GameObject(label,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            image.rectTransform.SetParent(transform,false);
            image.rectTransform.sizeDelta=new Vector2(width,height);
            image.rectTransform.anchoredPosition=new Vector2(x,y);
            image.raycastTarget=false;
            image.texture=navigation;
            return image;
        }

        // Each row of the 800 x 384 navigation atlas is 128 units high.
        static Rect Tile(float x,float width,int row) =>
            new Rect(x/800f,(2-row)/3f,width/800f,1f/3f);

        void ShowPage(int index)
        {
            Index=index;
            foreach (var part in artwork) part.texture=pages[index];
            if (caption)
            {
                caption.enabled=index<2;
                // Sample blank background just above the original letters so the
                // panel stays uniformly translucent while the label fades in.
                textArea.uvRect=caption.enabled
                    ? new Rect(originalTextUV.x,originalTextUV.yMax,originalTextUV.width,6f/960)
                    : originalTextUV;
                if (caption.enabled) caption.uvRect=new Rect(0,(1-index)*.5f,1,.5f);
            }
            back.uvRect=Tile(384,192,index==0 ? 0 : 1);
            dots.uvRect=Tile(576,224,index);
            next.uvRect=Tile(0,384,index==2 ? 2 : 0);
        }

        protected override int Hit(Vector3 p)
        {
            if (stationGuide) return Mathf.Abs(p.y-Row)<75f && Mathf.Abs(p.x)<220f ? Next : None;
            if (Mathf.Abs(p.y-Row)>62f) return None;
            if (Mathf.Abs(p.x-BackX)<96f) return Back;
            if (Mathf.Abs(p.x-NextX)<184f) return Next;
            if (Mathf.Abs(p.x-DotsX)<90f) return Mathf.RoundToInt((p.x-DotsX)/60f)+1;
            return None;
        }

        protected override void Activate(int action)
        {
            if (stationGuide) { closing=true; return; }
            int target=action==Back ? Index-1 : action==Next ? Index+1 : action;
            if (target==Index) return;
            if (target>=0 && target<pages.Length)
            {
                ShowPage(target);
                turn=TurnTime;
                return;
            }
            closing=true;
        }

        void LateUpdate()
        {
            float dt=KnightOrders.PresentationStep;
            age+=dt;
            turn=Mathf.Max(0,turn-dt);
            if (closing) exit+=dt;
            group.alpha=Mathf.SmoothStep(0,1,age/EnterTime)*(1-Mathf.SmoothStep(0,1,exit/ExitTime));
            Emphasize(next,focus==Next,dt);
            if (stationGuide) return;
            var tint=Color.white*(1f-.09f*Mathf.Sin(Mathf.PI*turn/TurnTime));
            foreach (var part in artwork) part.color=tint;
            if (caption) caption.color=tint;
            Emphasize(back,focus==Back,dt);
            Emphasize(dots,focus>=0 && focus<pages.Length,dt);
        }

        static void Emphasize(RawImage image,bool active,float dt)
        {
            float scale=Mathf.MoveTowards(image.transform.localScale.x,active ? 1.06f : 1f,dt*.65f);
            image.transform.localScale=Vector3.one*scale;
        }

        void OnDestroy()
        {
            if (stationFont) Destroy(stationFont);
            foreach (var texture in pages) if (texture) Resources.UnloadAsset(texture);
            if (navigation) Resources.UnloadAsset(navigation);
            if (captions) Resources.UnloadAsset(captions);
        }
    }
}
