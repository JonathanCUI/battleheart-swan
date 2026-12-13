using UnityEngine;
using UnityEngine.UI;

namespace Battleheart
{
    internal enum BattleDifficulty { Easy, Medium, Hard }

    // The title, difficulty strip and confirm button share one interaction plane.
    internal sealed class BattleBanner : MonoBehaviour
    {
        internal enum Page { Ready, Victory, Defeat }
        const float EnterTime=.40f, ExitTime=.19f;
        const float RowY=-21f, OptionStep=307f, ConfirmY=-169f;
        const int None=-1, Confirm=3;
        readonly RawImage[] options=new RawImage[3];
        readonly float[] emphasis=new float[3];
        int focus=None;
        internal BattleDifficulty Selection { get; private set; }
        internal Vector3 OptionPosition(BattleDifficulty level) => options[(int)level].transform.position;
        RawImage button, title;
        readonly RawImage[] sparks=new RawImage[9];
        CanvasGroup group;
        Transform board, viewer;
        TablePanelFacing facing;
        static readonly Vector3 RestPosition=new Vector3(0,4.26f,-3.25f);
        Texture2D atlas;
        float age, exitAge, hover;
        bool closing;
        struct Finger { public bool armed; public Vector3 previous; }
        readonly Finger[] fingers=new Finger[2];
        internal bool Confirmed => closing && exitAge>=ExitTime;
        internal bool Interactive => age>=EnterTime && !closing;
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
            panel.atlas=Resources.Load<Texture2D>("JungleBanner");
            // Stretch only the scenery below the crest so title and corners retain their proportions.
            panel.Tile("Crown",0,0,1280,350).rectTransform.anchoredPosition=new Vector2(0,186);
            var center=panel.Tile("Inlay",0,350,1280,76).rectTransform;
            center.sizeDelta=new Vector2(1280,222);
            center.anchoredPosition=new Vector2(0,-100);
            panel.Tile("Base",0,426,1280,150).rectTransform.anchoredPosition=new Vector2(0,-286);
            if (page!=Page.Ready)
                panel.Tile("Crest",page==Page.Victory?840:1020,768,144,144).rectTransform.anchoredPosition=new Vector2(0,264);
            panel.title=panel.Tile(page.ToString(),page==Page.Victory?640:0,page==Page.Defeat?760:600,640,160);
            panel.button=panel.Tile(page==Page.Ready?"Confirm":"Replay",page==Page.Ready?0:640,940,620,164);
            panel.button.rectTransform.anchoredPosition=new Vector2(0,ConfirmY);
            var strip=Resources.Load<Texture2D>("JungleDifficulty");
            panel.Selection=level;
            for (int i=0;i<panel.options.Length;i++)
            {
                var option=panel.options[i]=panel.Tile(((BattleDifficulty)i).ToString(),0,0,300,120);
                option.texture=strip;
                option.rectTransform.anchoredPosition=new Vector2((i-1)*OptionStep,RowY);
            }
            for(int i=0;i<panel.sparks.Length;i++)panel.sparks[i]=panel.Tile("Glimmer",656,776,128,128);
            panel.Present(0);
            return panel;
        }

        RawImage Tile(string label, int x, int y, int w, int h)
        {
            var image=new GameObject(label,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            image.rectTransform.SetParent(transform,false);
            image.rectTransform.sizeDelta=new Vector2(w,h);
            image.texture=atlas;
            image.uvRect=new Rect(x/1280f,1f-(y+h)/1120f,w/1280f,h/1120f);
            image.raycastTarget=false;
            return image;
        }

        void LateUpdate() => Present(Time.unscaledDeltaTime);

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
            transform.localScale=Vector3.one*(7.72f/1280f)*(.78f+.22f*settle+bounce-.08f*leave);
            group.alpha=Mathf.SmoothStep(0,1,enter*1.6f)*(1-leave*leave);
            title.rectTransform.anchoredPosition=new Vector2(0,114+36*(1-settle));
            title.rectTransform.localScale=Vector3.one*.85f;
            for (int i=0;i<options.Length;i++)
            {
                emphasis[i]=Mathf.MoveTowards(emphasis[i],focus==i ? 1 : 0,dt*10);
                options[i].uvRect=new Rect(i/3f,(int)Selection==i ? 0 : .5f,1f/3f,.5f);
                options[i].color=focus==i || (int)Selection==i ? Color.white : new Color(.85f,.92f,.89f);
                options[i].rectTransform.localScale=Vector3.one*(.98f+.055f*emphasis[i]);
            }
            hover=Mathf.MoveTowards(hover,focus==Confirm?1f:0f,dt*9);
            float press=Mathf.Sin(leave*Mathf.PI);
            button.rectTransform.localScale=Vector3.one*(.89f+.052f*hover-.10f*press);
            button.color=Color.Lerp(new Color(.94f,.87f,.77f),Color.white,Mathf.Max(hover,press));
            for(int i=0;i<sparks.Length;i++)
            {
                float pulse=.5f+.5f*Mathf.Cos(age*(2.6f+i*.23f)+i*4f);
                float k=i==0?.48f:i<3?.28f:.17f;
                Vector2 pos=i==0 ? new Vector2(-12,284) :
                    i<3 ? new Vector2((i==1?-1:1)*233*(1+.052f*hover),ConfirmY+56) :
                    new Vector2((i%2==0?1:-1)*(475+32*((i-3)/2)),Mathf.Repeat(age*63+i*136,320)-170);
                var light=sparks[i];
                light.rectTransform.anchoredPosition=pos;
                light.rectTransform.localScale=Vector3.one*k*(.45f+pulse);
                light.color=new Color(1,1,1,pulse*pulse*(i==1||i==2?.38f+.62f*hover:.92f));
            }
        }

        static int Hit(Vector3 p)
        {
            if (Mathf.Abs(p.y-ConfirmY)<74 && Mathf.Abs(p.x)<286) return Confirm;
            if (Mathf.Abs(p.y-RowY)>61) return None;
            int index=Mathf.RoundToInt(p.x/OptionStep)+1;
            return index>=0 && index<3 && Mathf.Abs(p.x-(index-1)*OptionStep)<147 ? index : None;
        }

        int Poke(int side,bool tracked,Vector3 position)
        {
            ref var finger=ref fingers[side];
            if (!tracked) { finger=default; return None; }
            var p=transform.InverseTransformPoint(position);
            p.z=Vector3.Dot(position-ButtonPosition,transform.forward);
            int touch=None;
            if (finger.armed && finger.previous.z<-.002f && p.z>=-.002f)
            {
                float fraction=(-.002f-finger.previous.z)/(p.z-finger.previous.z);
                touch=Hit(Vector3.Lerp(finger.previous,p,fraction));
                finger.armed=false;
            }
            if (p.z<-.012f) finger.armed=true;
            finger.previous=p;
            return touch;
        }

        internal bool Step(PointerFrame frame,bool pressed)
        {
            if (closing) return true;
            var plane=new Plane(transform.forward,ButtonPosition);
            bool hit=plane.Raycast(frame.ray,out float distance);
            var point=frame.ray.GetPoint(distance);
            var local=transform.InverseTransformPoint(point);
            focus=hit ? Hit(local) : None;
            int left=Poke(0,(frame.trackedTips&1)!=0,frame.leftIndexTip);
            int right=Poke(1,(frame.trackedTips&2)!=0,frame.rightIndexTip);
            int action=left!=None ? left : right;
            if (action==None && (frame.pinchEdges!=0 || pressed)) action=focus;
            if (Interactive && action==Confirm)
            {
                closing=true;
                Debug.Log("BATTLEHEART_BANNER_CONFIRM "+button.name);
            }
            else if (Interactive && action!=None) Selection=(BattleDifficulty)action;
            return action!=None || (hit && Mathf.Abs(local.x)<640 && Mathf.Abs(local.y)<361);
        }
    }
}
