using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Battleheart
{
    internal enum PlayerSpell { Ward, Flame, Rally }

    public sealed partial class KnightOrders
    {
        internal bool SpellGround(Ray ray, float maxDistance, out Vector3 local)
        {
            local = default;
            bool found = false;
            foreach (var surface in surfaces)
            {
                if (!surface.enabled || !surface.gameObject.activeInHierarchy ||
                    !surface.Raycast(ray, out var hit, maxDistance) || Vector3.Dot(hit.normal, board.up) < .42f) continue;
                local = board.InverseTransformPoint(hit.point);
                maxDistance = hit.distance;
                found = true;
            }
            return found;
        }

        internal void FindSpellTargets(PlayerSpell spell, Vector3 center, List<UnitHealth> result)
        {
            result.Clear();
            float radiusSquared = PlayerSpellBook.Radius * PlayerSpellBook.Radius;
            if (spell == PlayerSpell.Flame)
            {
                foreach (var enemy in enemies)
                    if (enemy && enemy.Alive && FlatSquare(LocalPosition(enemy.transform) - center) <= radiusSquared)
                        result.Add(enemy.GetComponent<UnitHealth>());
                return;
            }
            foreach (var hero in Party)
            {
                if (!hero || !hero.isActiveAndEnabled || !hero.Alive || FlatSquare(LocalPosition(hero.transform) - center) > radiusSquared) continue;
                result.Add(hero);
            }
        }

        internal float SpellFootRadius(UnitHealth unit) => radii[unit.transform] + .23f;
    }

    // The Station Pro bar and ground markers use board units. The palm simulator uses metres.
    internal sealed class PlayerSpellBook : MonoBehaviour
    {
        internal const float Radius = 4f;
        const float HandButtonSize = .046f;
        const float BarButtonSize = 2.1f;
        const float DesktopHoverHeight = Radius * 2f;
        static readonly Color[] Inks = { new Color(.30f,.78f,1f), new Color(1f,.51f,.16f), new Color(1f,.77f,.30f) };
        readonly Sprite[] art = new Sprite[4];
        readonly Image[] buttons = new Image[3];
        readonly Text[] timers = new Text[3];
        readonly double[] ready = new double[3];
        readonly List<UnitHealth> targets = new List<UnitHealth>();
        readonly List<Image> footprints = new List<Image>();
        string[] seconds;
        KnightOrders orders;
        Camera eye;
        Transform menu;
        Image area, pulse, carried;
        MeshRenderer tether;
        Mesh tetherMesh;
        readonly Vector3[] ribbon = new Vector3[4];
        readonly Color32[] ribbonColors = new Color32[4];
        Material areaMaterial, tetherMaterial, footprintMaterial;
        SpellEffect fire;
        SpellAccent fireball;
        double lastFingerTime;
        readonly List<UnitHealth> fireTargets = new List<UnitHealth>();
        double fireLandsAt = double.PositiveInfinity;
        Vector3 firePoint;
        int held = -1;
        internal bool Aiming => held>=0;
        Vector3 pressPoint;
        bool moved, mouseDrag, remoteDrag, waitForRelease;
        double openSince = -1, pulseStarted;
        Color pulseColor;

        internal static Sprite Art(int slot)
        {
            if(slot<3)return CampArt.Badge(slot+4);
            var texture = Resources.Load<Texture2D>("PlayerSpellIcons");
            return Sprite.Create(texture, new Rect(slot * 128, 0, 128, 128), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
        }

        static Image Picture(Transform parent, string label, Sprite sprite)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = Vector2.one;
            return image;
        }

        static Transform CanvasAt(Transform parent, string label)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(parent, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            return go.transform;
        }

        internal void Initialize(KnightOrders battlefield, Camera camera)
        {
            orders = battlefield;
            var durations=orders.Cooldowns;
            int longest=Mathf.Max(durations.ward,Mathf.Max(durations.flame,durations.rally));
            seconds=new string[longest+1];
            seconds[0]=string.Empty;
            for(int i=1;i<=longest;i++) seconds[i]=i.ToString();
            eye = camera;
            menu = CanvasAt(eye.transform, "Palm spells");
            for (int i = 0; i < art.Length; i++) art[i] = Art(i);
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i] = Picture(menu, ((PlayerSpell)i).ToString(), art[i]);
                button.transform.localPosition = ButtonOffset(i, false);
                var label = new GameObject("Cooldown", typeof(RectTransform), typeof(Text));
                label.transform.SetParent(button.transform, false);
                var text = timers[i] = label.GetComponent<Text>();
                text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                text.fontSize = 54;
                text.fontStyle = FontStyle.Bold;
                text.alignment = TextAnchor.MiddleCenter;
                text.rectTransform.sizeDelta = Vector2.one * 100;
                text.transform.localScale = Vector3.one * .01f;
                text.raycastTarget = false;
            }
            menu.gameObject.SetActive(false);
            carried = Picture(CanvasAt(eye.transform,"Held player spell"),"Spell",art[0]);
            carried.enabled = false;
            var ground = CanvasAt(orders.Board, "Player spell ground");
            ground.localRotation = Quaternion.Euler(90, 0, 0);
            var guideShader = Resources.Load<Shader>("PlayerSpellGuide");
            areaMaterial = new Material(guideShader) { renderQueue = 2995 };
            tetherMaterial = new Material(guideShader) { renderQueue = 2997 };
            footprintMaterial = new Material(guideShader) { renderQueue = 2996 };
            tetherMaterial.SetFloat("_Part", 1);
            footprintMaterial.SetFloat("_Part", 2);
            area = Picture(ground, "Aim radius", null);
            area.material = areaMaterial;
            area.rectTransform.sizeDelta = Vector2.one * (Radius * 2 / .9f);
            pulse = Picture(ground, "Cast confirmation", art[3]);
            pulse.rectTransform.sizeDelta = Vector2.one * 1.1f;
            area.enabled = pulse.enabled = false;

            var cord = new GameObject("Spell tether", typeof(MeshFilter), typeof(MeshRenderer));
            cord.transform.SetParent(ground, false);
            tether = cord.GetComponent<MeshRenderer>();
            tether.sharedMaterial = tetherMaterial;
            tetherMesh = new Mesh { name = "Spell tether ribbon" };
            tetherMesh.MarkDynamic();
            tetherMesh.vertices = ribbon;
            tetherMesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.right, Vector2.one };
            tetherMesh.triangles = new[] { 0, 1, 2, 2, 1, 3 };
            cord.GetComponent<MeshFilter>().sharedMesh = tetherMesh;
            tether.shadowCastingMode = ShadowCastingMode.Off;
            tether.receiveShadows = false;
            tether.enabled = false;
        }

        static Vector3 ButtonOffset(int i, bool bar) =>
            new Vector3((i-1)*1.35f, !bar && i==1 ? .77f : 0, 0);

        void PositionMenu(PointerFrame frame)
        {
            Transform parent = frame.remote ? orders.Board : eye.transform;
            if (menu.parent != parent)
            {
                menu.SetParent(parent, false);
                for (int i=0; i<buttons.Length; i++)
                    buttons[i].transform.localPosition = ButtonOffset(i, frame.remote);
            }
            if (frame.remote)
            {
                // Keep the three badges to the left of the grip and outside the command surface.
                menu.localPosition = new Vector3(-9.2f,-1f,-13.2f);
                menu.localRotation = Quaternion.Euler(26f,0,0);
                menu.localScale = Vector3.one * BarButtonSize;
                menu.gameObject.SetActive(true);
                return;
            }
            float size;
            Vector3 center;
            if (frame.mouse)
            {
                float depth = eye.nearClipPlane + .08f;
                center = eye.ViewportToWorldPoint(new Vector3(.22f,.19f,depth));
                size = Vector3.Distance(center, eye.ViewportToWorldPoint(new Vector3(.22f,.275f,depth)));
            }
            else
            {
                center = frame.spellPalm + Vector3.up * .076f;
                size = HandButtonSize;
                if (menu.gameObject.activeSelf)
                    center = Vector3.Lerp(menu.position, center, 1f-Mathf.Exp(-24f*Time.unscaledDeltaTime));
            }
            menu.SetPositionAndRotation(center, eye.transform.rotation);
            menu.localScale = Vector3.one * size;
            if (!menu.gameObject.activeSelf) orders.Sound.At(BattleCue.Palm, center);
            menu.gameObject.SetActive(true);
        }

        internal float RemoteHoverDepth { get; private set; }

        int Pick(PointerFrame frame)
        {
            Vector3 p;
            if (frame.mouse || frame.remote)
            {
                var plane = new Plane(menu.forward,menu.position);
                if (!plane.Raycast(frame.ray,out var t)) return -1;
                p = frame.ray.GetPoint(t);
            }
            else
            {
                if (!frame.rightPinchTracked) return -1;
                p = frame.rightHand;
            }
            var local = menu.InverseTransformPoint(p);
            if (Mathf.Abs(local.z) > .75f) return -1;
            float best = .60f*.60f;
            int slot = -1;
            for (int i=0; i<buttons.Length; i++)
            {
                float dist = ((Vector2)(local-buttons[i].transform.localPosition)).sqrMagnitude;
                if (dist<best) { best=dist; slot=i; }
            }
            if (slot>=0 && frame.remote)
                RemoteHoverDepth=Vector3.Dot(p-frame.ray.origin,frame.ray.direction);
            return slot;
        }

        void PaintMenu(int hover)
        {
            for (int i=0; i<buttons.Length; i++)
            {
                int left = Mathf.Clamp(Mathf.CeilToInt((float)(ready[i]-Time.timeAsDouble)),0,seconds.Length-1);
                buttons[i].enabled = timers[i].enabled = held != i;
                Color tint = left>0 ? new Color(.36f,.36f,.36f,.9f) : Color.white;
                if (held >= 0) tint.a = .45f;
                buttons[i].color = tint;
                timers[i].color = new Color(1, 1, 1, tint.a);
                buttons[i].transform.localScale = Vector3.one * (i==hover && left==0 ? 1.13f : 1f);
                timers[i].text = seconds[left];
            }
        }

        internal bool Step(PointerFrame frame, bool available)
        {
            RemoteHoverDepth=0;
            if (waitForRelease)
            {
                waitForRelease = frame.down || frame.awaitingHand;
                return true;
            }
            if (!orders.isActiveAndEnabled || orders.EntryLocked || frame.cancelSpell || (!available && held>=0))
            {
                bool consumed = held >= 0;
                Cancel();
                waitForRelease = consumed && frame.down;
                return consumed;
            }
            if (held >= 0) return Drag(frame);
            if (!frame.remote && (!available || !frame.palmMenu))
            {
                HideMenu();
                return false;
            }
            if (openSince < 0) openSince = Time.unscaledTimeAsDouble;
            if (!frame.mouse && !frame.remote && Time.unscaledTimeAsDouble-openSince < .12) return false;
            PositionMenu(frame);
            int hover = available && (!frame.remote || frame.valid) ? Pick(frame) : -1;
            PaintMenu(hover);
            if (hover < 0) return false;
            int hand = frame.mouse || frame.remote ? 2 : 1;
            if (frame.valid && frame.owner==hand && (frame.pinchEdges & (1<<hand))!=0)
            {
                if (ready[hover] > Time.timeAsDouble)
                {
                    if (!frame.remote) HideMenu();
                    waitForRelease=true;
                    return true;
                }
                held = hover;
                lastFingerTime = Time.unscaledTimeAsDouble;
                Debug.Log($"BATTLEHEART_PALM pick {(PlayerSpell)held}");
                orders.Sound.At(BattleCue.PickSpell, menu.position);
                mouseDrag = frame.mouse;
                remoteDrag = frame.remote;
                pressPoint = mouseDrag ? eye.WorldToScreenPoint(frame.ray.GetPoint(1f)) : frame.rightHand;
                carried.sprite = art[hover];
                Color32 lineColor = Color.Lerp(Inks[hover], Color.white, .48f);
                for (int i = 0; i < ribbonColors.Length; i++) ribbonColors[i] = lineColor;
                tetherMesh.colors32 = ribbonColors;
                carried.transform.parent.localScale = menu.lossyScale * .70f;
                FollowPointer(frame);
                carried.enabled = true;
                moved = false;
                PaintMenu(-1);
            }
            return true;
        }

        void FollowPointer(PointerFrame frame)
        {
            var point = frame.rightHand + orders.Board.up * (.20f * carried.transform.parent.lossyScale.x);
            if (remoteDrag)
            {
                float depth = Vector3.Dot(menu.position-frame.ray.origin, frame.ray.direction);
                point = frame.ray.GetPoint(Mathf.Max(.1f,depth));
            }
            else if (mouseDrag)
            {
                var screen = eye.WorldToScreenPoint(frame.ray.GetPoint(1f));
                screen.z = eye.nearClipPlane + .08f;
                point = eye.ScreenToWorldPoint(screen);
            }
            carried.rectTransform.sizeDelta = Vector2.one;
            carried.transform.position = point;
        }

        float WorldPerPixel(Vector3 point)
        {
            float halfHeight = eye.orthographic ? eye.orthographicSize :
                Mathf.Max(eye.nearClipPlane, eye.WorldToViewportPoint(point).z) * Mathf.Tan(eye.fieldOfView * .5f * Mathf.Deg2Rad);
            return 2f * halfHeight / Mathf.Max(1, eye.pixelHeight);
        }

        void ShowAim(Vector3 local)
        {
            var board = orders.Board;
            Color ink = Inks[held];
            var center = board.TransformPoint(local + Vector3.up * .055f);
            area.transform.position = center;
            area.color = ink;
            Vector3 up = board.up;
            if (remoteDrag)
            {
                carried.transform.position = center + board.TransformVector(Vector3.up * 2.5f);
            }
            else if (mouseDrag)
            {
                // The mouse supplies the ground position in lieu of a tracked hand.
                float height = board.TransformVector(Vector3.up * DesktopHoverHeight).magnitude;
                Ray upperRay = eye.ViewportPointToRay(new Vector3(.5f, .95f, 0));
                Plane margin = new Plane(Vector3.Cross(upperRay.direction, eye.transform.right), upperRay.origin);
                float rise = Vector3.Dot(margin.normal, up);
                if (rise > .001f)
                    height = Mathf.Clamp(-margin.GetDistanceToPoint(center) / rise, 0f, height);
                var hover = center + up * height;
                carried.transform.position = hover;
                float diameter = WorldPerPixel(hover) * eye.pixelHeight * .08f;
                carried.rectTransform.sizeDelta = Vector2.one * (diameter / carried.transform.parent.lossyScale.x);
            }
            var badge = carried.transform.position;
            // Shorten along the board normal to the visible edge of the round badge.
            // In perspective, a fraction of screen length is not the same fraction in world space.
            var badgeScreen = eye.WorldToScreenPoint(badge);
            var centerScreen = eye.WorldToScreenPoint(center);
            float radiusPixels = carried.rectTransform.rect.width * carried.transform.lossyScale.x * .47f / WorldPerPixel(badge);
            float span = Vector2.Distance(badgeScreen, centerScreen);
            float clip = Mathf.Clamp01(radiusPixels / Mathf.Max(1f, span));
            if (!eye.orthographic)
                clip = clip * badgeScreen.z / Mathf.Max(.0001f, Mathf.Lerp(centerScreen.z, badgeScreen.z, clip));
            var start = Vector3.Lerp(badge, center, clip);
            Vector3 view = eye.orthographic ? eye.transform.forward : (badge - eye.transform.position).normalized;
            var across = Vector3.Cross(up, view).normalized;
            Vector3 top = across * (1.9f * WorldPerPixel(start));
            Vector3 bottom = across * (1.9f * WorldPerPixel(center));
            Transform space = tether.transform;
            ribbon[0] = space.InverseTransformPoint(start - top);
            ribbon[1] = space.InverseTransformPoint(start + top);
            ribbon[2] = space.InverseTransformPoint(center - bottom);
            ribbon[3] = space.InverseTransformPoint(center + bottom);
            tetherMesh.vertices = ribbon;
            tetherMesh.RecalculateBounds();
            Color light = Color.Lerp(ink, Color.white, .40f);

            orders.FindSpellTargets((PlayerSpell)held, local, targets);
            for (int i = 0; i < targets.Count; i++)
            {
                if (i == footprints.Count)
                {
                    var mark = Picture(area.transform.parent, "Affected unit", null);
                    mark.material = footprintMaterial;
                    footprints.Add(mark);
                }
                var foot = footprints[i];
                var where = board.InverseTransformPoint(targets[i].transform.position);
                where.y = local.y + .085f;
                foot.transform.position = board.TransformPoint(where);
                foot.rectTransform.sizeDelta = Vector2.one * (orders.SpellFootRadius(targets[i]) * 2 / .9f);
                foot.color = light;
                foot.enabled = true;
            }
            HideFootprintsFrom(targets.Count);
        }

        void HideFootprintsFrom(int index)
        {
            for (int i = index; i < footprints.Count; i++) footprints[i].enabled = false;
        }

        bool Drag(PointerFrame frame)
        {
            bool rayDrag = mouseDrag || remoteDrag;
            // SwanPointer marks short gaps for the captured hand for up to 100 ms.
            if (!rayDrag && frame.owner==1 && frame.awaitingHand) return true;
            // On Swan the aim pose can outlive both fingertip positions when opening the hand.
            // It may confirm the last visible preview, but must never move it or start a cast.
            bool aimFallback = frame.rightAimTracked && Time.unscaledTimeAsDouble-lastFingerTime < .10;
            if (!frame.valid || frame.owner != (rayDrag?2:1) || frame.remote != remoteDrag ||
                frame.mouse != mouseDrag || (!rayDrag && !frame.rightPinchTracked && !aimFallback))
            {
                Debug.Log($"BATTLEHEART_PALM cancel {(PlayerSpell)held} tracking");
                Cancel();
                waitForRelease=frame.down || frame.awaitingHand;
                return true;
            }
            // Opening the fingers shifts their midpoint. Commit the last preview
            // seen while pinched, including its highlighted recipients.
            if (!rayDrag && !frame.down)
            {
                if (area.enabled) Cast();
                else Debug.Log($"BATTLEHEART_PALM cancel {(PlayerSpell)held} no ground preview");
                Cancel();
                return true;
            }
            if (!rayDrag && !frame.rightPinchTracked) return true;
            lastFingerTime=Time.unscaledTimeAsDouble;
            Ray aim = rayDrag ? frame.ray : new Ray(frame.rightHand, -orders.Board.up);
            // The bar is outside the battlefield. Releasing on a badge must never cast through it.
            if (remoteDrag) moved = Pick(frame)<0;
            else if (mouseDrag)
            {
                Vector2 delta = eye.WorldToScreenPoint(aim.GetPoint(1f))-pressPoint;
                moved |= delta.sqrMagnitude > 64f;
            }
            else moved |= (frame.rightHand-pressPoint).sqrMagnitude > .025f*.025f;
            Vector3 local = default;
            bool valid = moved && orders.SpellGround(aim,eye.farClipPlane,out local);
            if (remoteDrag && valid)
                RemoteHoverDepth=Vector3.Dot(orders.Board.TransformPoint(local)-aim.origin,aim.direction);
            if (frame.palmMenu || remoteDrag)
            {
                PositionMenu(frame);
                PaintMenu(-1);
            }
            else HideMenu();
            if (!rayDrag || !valid) FollowPointer(frame);
            area.enabled = tether.enabled = valid;
            if (valid) ShowAim(local);
            else HideFootprintsFrom(0);
            if (!frame.down)
            {
                if (valid) Cast();
                ClearDrag();
                if (remoteDrag) PaintMenu(-1);
                else HideMenu();
            }
            return true;
        }

        void Cast()
        {
            Debug.Log($"BATTLEHEART_PALM cast {(PlayerSpell)held} targets={targets.Count}");
            ready[held]=Time.timeAsDouble+orders.Cooldowns.Palm((PlayerSpell)held);
            pulse.transform.position=area.transform.position;
            pulseStarted=Time.unscaledTimeAsDouble;
            pulseColor=Inks[held];
            pulse.transform.localScale=Vector3.one*.55f;
            pulse.color=pulseColor;
            pulse.enabled=true;
            if ((PlayerSpell)held==PlayerSpell.Flame)
            {
                if (!fire) fire=SpellEffect.Create(orders.Board, "HCFX_Meteor_03_Area", "Player meteor rain", Radius / 8f);
                fire.PlayMeteorRain(area.transform.position);
                if (!fireball) fireball = SpellAccent.Create(orders.Board, PlayerSpell.Flame);
                fireball.Launch(carried.transform.position, area.transform.position);
                firePoint = area.transform.position;
                orders.Sound.At(BattleCue.RainCast, firePoint);
                fireTargets.Clear();
                fireTargets.AddRange(targets);
                // The first stone falls 20 prefab units at 50 units/s, independent of tabletop scale.
                fireLandsAt = Time.timeAsDouble + SpellAccent.FlightTime;
            }
            else
            {
                orders.Sound.At((PlayerSpell)held == PlayerSpell.Ward ? BattleCue.Ward : BattleCue.Rally, area.transform.position);
                foreach (var unit in targets)
                    if ((PlayerSpell)held == PlayerSpell.Ward) unit.RaiseShield();
                    else unit.Inspire();
            }
        }

        void LateUpdate()
        {
            if (Time.timeAsDouble >= fireLandsAt)
            {
                fireLandsAt = double.PositiveInfinity;
                orders.Sound.At(BattleCue.RainHits, firePoint);
                foreach (var unit in fireTargets)
                    if (unit && unit.isActiveAndEnabled && unit.Alive) unit.GetComponent<SkeletonTarget>().Hit(false, orders.Combat.rain);
                fireTargets.Clear();
            }
            if (!pulse || !pulse.enabled) return;
            float t=(float)(Time.unscaledTimeAsDouble-pulseStarted)/.20f;
            if (t>=1f) {pulse.enabled=false;return;}
            pulse.transform.localScale=Vector3.one*Mathf.Lerp(.55f,1f,Mathf.SmoothStep(0,1,t));
            var c=pulseColor;c.a=1f-t;pulse.color=c;
        }
        void HideMenu()
        {
            openSince=-1;
            menu.gameObject.SetActive(false);
        }
        void ClearDrag()
        {
            held=-1;
            waitForRelease=false;
            if (area) area.enabled=false;
            if (tether) tether.enabled=false;
            if (carried) carried.enabled=false;
            HideFootprintsFrom(0);
            targets.Clear();
        }
        internal void Cancel()
        {
            ClearDrag();
            if (menu) HideMenu();
        }
        void OnDestroy()
        {
            if (menu) Destroy(menu.gameObject);
            if (carried) Destroy(carried.transform.parent.gameObject);
            if (area) Destroy(area.transform.parent.gameObject);
            if (fire) Destroy(fire.gameObject);
            if (fireball) Destroy(fireball.gameObject);
            if (areaMaterial) Destroy(areaMaterial);
            if (tetherMaterial) Destroy(tetherMaterial);
            if (tetherMesh) Destroy(tetherMesh);
            if (footprintMaterial) Destroy(footprintMaterial);
            foreach (var sprite in art) if (sprite) Destroy(sprite);
        }
    }
}
