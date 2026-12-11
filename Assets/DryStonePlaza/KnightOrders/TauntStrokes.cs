using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Battleheart
{
    internal sealed class TauntStrokes
    {
        sealed class Alert
        {
            internal SpriteRenderer image;
            internal SkeletonTarget target;
            internal CapsuleCollider capsule;
            internal double began;
        }

        const int FrameCount = 16;
        readonly Sprite[] frames = new Sprite[FrameCount];
        readonly List<Alert> alerts = new List<Alert>();
        readonly Transform board;
        readonly ParticleSystem[] echoes = new ParticleSystem[2];
        readonly MeleeSurface[] pending = new MeleeSurface[2];

        internal TauntStrokes(Transform board)
        {
            this.board = board;
            var sheet = Resources.Load<Texture2D>("PaladinTauntStrokes");
            int cell = sheet.width / 8;
            for (int i = 0; i < frames.Length; i++)
            {
                var rect = new Rect(i % 4 * cell, sheet.height - (5 + i / 4) * cell, cell, cell);
                frames[i] = Sprite.Create(sheet, rect, Vector2.one * .5f, cell, 0, SpriteMeshType.FullRect);
            }
        }

        internal void Tap(MeleeSurface shield, bool accent) => pending[accent ? 1 : 0] = shield;

        internal void Mark(SkeletonTarget enemy)
        {
            Alert item = null;
            foreach (var alert in alerts)
                if (!alert.image.enabled) { item = alert; break; }
            if (item == null)
            {
                var go = new GameObject("Taunt stroke", typeof(SpriteRenderer));
                go.layer = board.gameObject.layer;
                go.transform.SetParent(board, false);
                go.transform.localScale = Vector3.one * 1.06f;
                item = new Alert { image = go.GetComponent<SpriteRenderer>() };
                item.image.shadowCastingMode = ShadowCastingMode.Off;
                item.image.receiveShadows = false;
                alerts.Add(item);
            }
            item.target = enemy;
            item.capsule = enemy.GetComponent<CapsuleCollider>();
            item.began = Time.timeAsDouble;
            item.image.enabled = true;
        }

        internal void Draw(Quaternion view)
        {
            for (int i = 0; i < pending.Length; i++)
            {
                var shield = pending[i];
                pending[i] = null;
                if (!shield || !shield.TryGetShieldContact(out var point)) continue;
                var echo = echoes[i];
                if (!echo)
                {
                    echo = Object.Instantiate(Resources.Load<GameObject>("CombatVfx/Burst_rings"), board, false).GetComponent<ParticleSystem>();
                    echoes[i] = echo;
                    echo.transform.localScale = Vector3.one * (i == 0 ? .33f : .49f);
                    foreach (var part in echo.GetComponentsInChildren<ParticleSystem>())
                    {
                        var main = part.main;
                        main.simulationSpeed = 1.45f;
                    }
                }
                echo.transform.SetPositionAndRotation(point, Quaternion.LookRotation(shield.transform.forward, board.up));
                echo.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                echo.Play(true);
            }
            var right = view * Vector3.right;
            var towardsEye = view * Vector3.back;
            float scale = board.lossyScale.y;
            foreach (var a in alerts)
            {
                if (!a.image.enabled) continue;
                float t = (float)(Time.timeAsDouble - a.began) / .72f;
                if (t >= 1f || !a.target || !a.target.Alive || !a.target.Taunted)
                {
                    a.image.enabled = false;
                    continue;
                }
                var c = a.capsule;
                var brow = c.transform.TransformPoint(c.center + Vector3.up * (c.height * .37f));
                float side = c.transform.TransformVector(Vector3.right * c.radius).magnitude;
                var position = brow + right * (side + .13f * scale) + board.up * (.15f * t * scale);
                a.image.transform.SetPositionAndRotation(position + towardsEye * (.13f * scale), view);
                a.image.sprite = frames[Mathf.Clamp((int)(t * FrameCount), 0, FrameCount - 1)];
            }
        }

        internal void Hide()
        {
            System.Array.Clear(pending, 0, pending.Length);
            foreach (var a in alerts) if (a.image) a.image.enabled = false;
            foreach (var echo in echoes) if (echo) echo.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        internal void Dispose()
        {
            foreach (var a in alerts) if (a.image) Object.Destroy(a.image.gameObject);
            foreach (var echo in echoes) if (echo) Object.Destroy(echo.gameObject);
            foreach (var sprite in frames) if (sprite) Object.Destroy(sprite);
        }
    }
}
