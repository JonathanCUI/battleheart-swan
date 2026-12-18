using UnityEngine;
using UnityEngine.UI;

namespace Battleheart
{
    internal enum BattleDifficulty { Easy, Medium, Hard }

    // The title, difficulty strip and confirm button share one interaction plane.
    internal sealed class BattleBanner : TablePanel
    {
        internal enum Page { Ready, Victory, Defeat }
        const float EnterTime=.40f, ExitTime=.19f;
        const float RowY=-62f, OptionStep=197f, ConfirmY=-166f;
        const int Confirm=3;
        readonly RawImage[] options=new RawImage[3];
        readonly float[] emphasis=new float[3];
        internal BattleDifficulty Selection { get; private set; }
        internal Vector3 OptionPosition(BattleDifficulty level) => options[(int)level].transform.position;
        RawImage button, title;
        CanvasGroup group;
        Transform board, viewer;
        TablePanelFacing facing;
        static readonly Vector3 RestPosition=new Vector3(0,7.49f,-1.55f);
        Texture2D atlas;
        float age, exitAge, hover;
        internal bool Confirmed => closing && exitAge>=ExitTime;
        internal override bool Interactive => age>=EnterTime && !closing;
        internal Vector3 ButtonPosition => button.transform.position;

        internal static BattleBanner Show(Transform board, Page page, BattleDifficulty level)
        {
            var root=new GameObject("Battle banner",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup));
            var rect=(RectTransform)root.transform;
            rect.SetParent(board,false);
            rect.sizeDelta=new Vector2(1280,722);
            root.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            var panel=root.AddComponent<BattleBanner>();
            panel.group=root.GetComponent<CanvasGroup>();
            panel.board=board;
            panel.viewer=Camera.main.transform;
            panel.atlas=CampArt.Atlas;
            panel.Tile("Antlers",0,0,1280,720);
            panel.title=panel.Tile(page.ToString(),1280,208*(int)page,688,208);
            panel.button=panel.Tile(page==Page.Ready?"Confirm":"Replay",page==Page.Ready?680:1138,720,458,148);
            panel.button.rectTransform.anchoredPosition=new Vector2(0,ConfirmY);
            panel.Selection=level;
            for(int i=0;i<panel.options.Length;i++)
            {
                var option=panel.options[i]=panel.Tile(((BattleDifficulty)i).ToString(),0,0,224,112);
                option.rectTransform.anchoredPosition=new Vector2((i-1)*OptionStep,RowY);
            }
            panel.Present(0);
            return panel;
        }

        RawImage Tile(string label, int x, int y, int w, int h)
        {
            var image=new GameObject(label,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            image.rectTransform.SetParent(transform,false);
            image.rectTransform.sizeDelta=new Vector2(w,h);
            image.texture=atlas;
            image.uvRect=CampArt.UV(x,y,w,h);
            image.raycastTarget=false;
            return image;
        }

        void LateUpdate() => Present(KnightOrders.PresentationStep);

        void Present(float dt)
        {
            age+=dt;
            if (closing) exitAge+=dt;
            float enter=Mathf.Clamp01(age/EnterTime);
            float leave=Mathf.Clamp01(exitAge/ExitTime);
            float settle=1f-Mathf.Pow(1f-enter,3);
            float rise=(settle-1)*.55f+leave*leave*.27f;
            transform.localPosition=RestPosition+Vector3.up*rise;
            // Keep the button under the pointer while the player is confirming.
            transform.rotation=facing.Update(board,board.TransformPoint(RestPosition),viewer.position,dt,closing || focus!=None);
            float bounce=.08f*Mathf.Sin(enter*Mathf.PI);
            transform.localScale=Vector3.one*(19.6f/1280f)*(.78f+.22f*settle+bounce-.08f*leave);
            group.alpha=Mathf.SmoothStep(0,1,enter*1.6f)*(1-leave*leave);
            title.rectTransform.anchoredPosition=new Vector2(0,49+36*(1-settle));
            title.rectTransform.localScale=Vector3.one;
            for (int i=0;i<options.Length;i++)
            {
                emphasis[i]=Mathf.MoveTowards(emphasis[i],focus==i ? 1 : 0,dt*10);
                options[i].uvRect=CampArt.UV(i*224,(int)Selection==i?832:720,224,112);
                options[i].color=focus==i || (int)Selection==i ? Color.white : new Color(.85f,.92f,.89f);
                options[i].rectTransform.localScale=Vector3.one*(.98f+.055f*emphasis[i]);
            }
            hover=Mathf.MoveTowards(hover,focus==Confirm?1f:0f,dt*9);
            float press=Mathf.Sin(leave*Mathf.PI);
            button.rectTransform.localScale=Vector3.one*(1f+.052f*hover-.10f*press);
            button.color=Color.Lerp(new Color(.94f,.87f,.77f),Color.white,Mathf.Max(hover,press));

        }

        protected override int Hit(Vector3 p)
        {
            if (Mathf.Abs(p.y-ConfirmY)<51 && Mathf.Abs(p.x)<194) return Confirm;
            if (Mathf.Abs(p.y-RowY)>47) return None;
            int index=Mathf.RoundToInt(p.x/OptionStep)+1;
            return index>=0 && index<3 && Mathf.Abs(p.x-(index-1)*OptionStep)<97 ? index : None;
        }

        protected override void Activate(int action)
        {
            if (action==Confirm)
            {
                closing=true;
                Debug.Log("BATTLEHEART_BANNER_CONFIRM "+button.name);
            }
            else Selection=(BattleDifficulty)action;
        }
    }
}
