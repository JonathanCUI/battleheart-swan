using UnityEngine;
using UnityEngine.UI;

namespace Battleheart
{
    // The same atlas serves the tabletop panels, unit bars and hand spell badges.
    internal static class CampArt
    {
        static Texture2D texture;
        internal static Texture2D Atlas => texture ? texture : texture=Resources.Load<Texture2D>("CanopyUI");
        internal static Rect UV(float x,float y,float w,float h) => new Rect(x/2048f,1f-(y+h)/2048f,w/2048f,h/2048f);
        internal static Sprite Badge(int i)=>Sprite.Create(Atlas,new Rect(192*i,656,192,192),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        internal static Transform Plane(Transform parent,string name,float pixel)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Canvas));
            go.transform.SetParent(parent,false);
            go.transform.localScale=Vector3.one*pixel;
            go.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            return go.transform;
        }
        internal static RawImage Picture(Transform parent,string name,Rect uv,float x,float y,float w,float h)
        {
            var image=new GameObject(name,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            image.rectTransform.SetParent(parent,false);
            image.texture=Atlas;image.uvRect=uv;image.raycastTarget=false;
            image.rectTransform.anchoredPosition=new Vector2(x,y);
            image.rectTransform.sizeDelta=new Vector2(w,h);
            return image;
        }
        internal sealed class Meter
        {
            readonly RawImage fill,trail;
            readonly float width;
            readonly Rect art;
            readonly Transform root;
            public Meter(Transform parent,bool enemy,float w,float y=0,float thickness=1)
            {
                width=w;float h=w*.1667f*thickness;
                var frame=Picture(parent,"Life",UV(720,1420,384,64),0,y,w,h);
                root=frame.transform;
                trail=Picture(root,"Loss",UV(720,1618,384,64),0,0,w,h);
                art=UV(720,enemy?1552:1486,384,64);
                fill=Picture(root,"Current",art,0,0,w,h);
            }
            internal void Draw(float value,float recent,bool focus=false)
            {
                root.localScale=focus?new Vector3(1.06f,1.35f,1):Vector3.one;
                DrawPart(fill,art,value);
                DrawPart(trail,UV(720,1618,384,64),recent);
            }
            void DrawPart(RawImage image,Rect uv,float t)
            {
                float f=Mathf.Clamp01(t);
                image.enabled=f>.001f;
                f=f>=1?1:.075f+f*.85f;
                uv.width*=f;
                image.uvRect=uv;
                var rect=image.rectTransform;
                rect.sizeDelta=new Vector2(width*f,rect.sizeDelta.y);
                rect.anchoredPosition=new Vector2(width*(f-1)*.5f,0);
            }
        }
    }

    internal sealed class CampHud : MonoBehaviour
    {
        Transform board,viewer;
        TablePanelFacing facing;
        RawImage wave,title,move,fill,loss;
        Emberwing boss;
        Texture2D art;
        float trail=1;
        const float Width=782f, Height=22f;
        int lastCall=-1;
        static Rect Cut(float x,float y,float w,float h)=>new Rect(x/1024,1-(y+h)/512,w/1024,h/512);
        RawImage Piece(string name,float x,float y,float w,float h,Rect uv=default)
        {
            var image=CampArt.Picture(title.transform,name,uv,x,y,w,h);
            image.texture=art;
            return image;
        }
        void Build()
        {
            art=Resources.Load<Texture2D>("WyrmUI");
            title=CampArt.Picture(transform,"Emberwing",Cut(0,0,1024,152),0,0,1024,152);
            title.texture=art;
            title.transform.localScale=Vector3.one*.67f;
            loss=Piece("Recent loss",0,-29,Width,Height);
            fill=Piece("Health",0,-29,Width,Height);
            move=Piece("Warning",0,-96,446,90);
            move.enabled=false;
            title.gameObject.SetActive(false);
        }
        internal static CampHud Create(Transform board,Emberwing boss)
        {
            var root=CampArt.Plane(board,"Camp progress",.018f);
            var bar=root.gameObject.AddComponent<CampHud>();
            bar.board=board;bar.viewer=Camera.main.transform;bar.boss=boss;
            bar.wave=CampArt.Picture(root,"Wave",default,0,0,360,116);
            bar.Build();
            bar.SetWave(0);
            return bar;
        }
        internal void SetWave(int i) => wave.uvRect=CampArt.UV(i%3*360,960+(i/3)*116,360,116);
        // Only the inside of the bar is clipped. Its outline, gems and title never stretch.
        static void Draw(RawImage strip,float amount,float top)
        {
            strip.enabled=amount>0;
            if(!strip.enabled)return;
            strip.uvRect=Cut(112,top,800f*amount,Height);
            strip.rectTransform.sizeDelta=new Vector2(Width*amount,Height);
            strip.rectTransform.anchoredPosition=new Vector2(Width*(amount-1)*.5f,-29);
        }
        void ShowWarning()
        {
            int call=boss.State switch {
                Emberwing.Phase.Breath=>0,
                Emberwing.Phase.Volley=>1,
                Emberwing.Phase.Descent=>2,
                Emberwing.Phase.Roar=>3,
                Emberwing.Phase.Fallen when boss.HasAdds=>4,
                Emberwing.Phase.Approach or Emberwing.Phase.Entrance=>5,
                _=>-1
            };
            if(call==lastCall)return;
            lastCall=call;
            move.enabled=call>=0;
            if(move.enabled)move.uvRect=Cut(call%2*456+5,224+call/2*91,446,90);
        }
        void LateUpdate()
        {
            if(!viewer)return;
            var pos=board.TransformPoint(new Vector3(0,boss && boss.Started?8.95f:8.10f,5.65f));
            transform.SetPositionAndRotation(pos,facing.Update(board,pos,viewer.position,Time.unscaledDeltaTime));
            if(!boss || !boss.Started)return;
            if(wave.enabled){wave.enabled=false;title.gameObject.SetActive(true);}
            ShowWarning();
            float value=Mathf.Clamp01(boss.Life.Current/boss.Life.Maximum);
            trail=Mathf.MoveTowards(trail,value,Time.deltaTime*.18f);
            Draw(fill,value,161);Draw(loss,trail,193);
        }
    }
}
