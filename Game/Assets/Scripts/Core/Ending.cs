using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace JeongHouse
{
    /// <summary>
    /// The end when you do not get out in five days. You come to on the floor of the owner's room in the red light of
    /// its lamp. All five of them are there. They come in from all sides and look down at you, a moment of quiet, then
    /// they all go at you at once: the crawler drags you by the leg, the others bite, and the owner comes last, face
    /// first. No words: only what you see and hear.
    /// </summary>
    internal static class EndingDevoured
    {
        // on the floor of the master bedroom, head towards the north wall, beside the nest
        private static readonly Vector3 Lie = House.P(10.4f, 3.05f, 7.6f);
        private static readonly Rect Room = new Rect(9.35f * House.Scale, 5.95f * House.Scale, 2.15f * House.Scale, 3.6f * House.Scale);   // clear floor

        private struct Eater
        {
            public Monster M;
            public Vector3 Final, Dir;
            public float Yaw, Reach, Lean, LungeAt;
            public bool Crawler;
        }

        private static float Smooth(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }

        /// <summary>A lunge: in fast, back slower.</summary>
        private static float Pulse(float t) => t < 0f ? 0f : t < 0.09f ? t / 0.09f : Mathf.Max(0f, 1f - (t - 0.09f) / 0.32f);

        public static IEnumerator Play(Game g, List<Monster> monsters)
        {
            Player p = g.Player;
            Transform cam = p.Cam.transform;

            // ---- black: the house goes quiet, the five are put round you
            g.Ui.FadeTo(1f, 0.5f);
            yield return new WaitForSeconds(0.7f);
            foreach (Monster m in monsters)
                if (m != null) m.gameObject.SetActive(false);
            if (p.Held != null)
            {
                p.Held.gameObject.SetActive(false);
                p.Held = null;
            }
            p.State = Player.Mode.Cutscene;
            p.CC.enabled = false;
            p.Health = 25f;
            p.Dying = 0f;
            PostFx.Death = 0.1f;
            p.transform.position = Lie;
            p.Flashlight.enabled = true;
            Vector3 eye = Lie + Vector3.up * 0.22f;
            Quaternion lying = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            cam.SetPositionAndRotation(eye, lying);

            // a dim red light over the floor (the lamp alone leaves their faces black)
            var glowGo = new GameObject("EndingGlow");
            glowGo.transform.position = Lie + new Vector3(0.6f, 1.9f, -0.4f);
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.32f, 0.22f);
            glow.intensity = 1.1f;
            glow.range = 4.5f;
            glow.shadows = LightShadows.None;

            var eaters = new List<Eater>();
            Add<Jeong>(MonsterKind.Jeong, 0f, 0.9f);
            Add<Pig>(MonsterKind.Pig, 62f, 0.95f);
            Add<Yang>(MonsterKind.Yang, 125f, 0.9f);
            Add<Jw>(MonsterKind.Jw, 198f, 1.05f, true);
            Add<Chichi>(MonsterKind.Chichi, 282f, 0.9f);

            void Add<T>(MonsterKind kind, float angle, float r, bool crawler = false) where T : Monster
            {
                float a = angle * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 final = Lie + dir * r;
                Vector3 start = Lie + dir * (r + 0.95f);
                start.x = Mathf.Clamp(start.x, Room.xMin, Room.xMax);
                start.z = Mathf.Clamp(start.z, Room.yMin, Room.yMax);
                if (NavMesh.SamplePosition(start, out NavMeshHit h, 1f, NavMesh.AllAreas)) start = h.position;
                float yaw = Mathf.Atan2(-dir.x, -dir.z) * Mathf.Rad2Deg;   // facing you
                T m = Monster.Create<T>(kind, start, yaw);
                m.Scripted = true;
                eaters.Add(new Eater { M = m, Final = final, Dir = -dir, Yaw = yaw, Reach = crawler ? 0.45f : 0.22f, Crawler = crawler, LungeAt = -99f });
            }

            // ---- you come to; they come in
            g.Ui.FadeTo(0f, 1.6f);
            Sfx.Play2D("stinger", 0.9f);
            Sfx.Play2D("gasp", 0.8f, 0.9f);
            foreach (Eater e in eaters) e.M.WalkTo(e.Final, e.Crawler ? 1.1f : 0.85f);
            Eater jeong = eaters[0];
            if (jeong.M.Voice != null && jeong.M.Voice.clip != null) jeong.M.Voice.Play();
            float t = 0f;
            int look = 0;
            float nextLook = 0.9f;
            Quaternion gaze = lying;
            bool pigSpoke = false, yangSpoke = false;
            while (t < 3.4f)
            {
                t += Time.deltaTime;
                p.Fear = 1f;
                if (t > nextLook && look < eaters.Count)
                {
                    // the eyes go from one to the next as they come
                    int[] order = { 0, 4, 1, 2, 3 };
                    Monster m = eaters[order[look]].M;
                    gaze = Quaternion.LookRotation(m.HeadPos - eye, Vector3.forward);
                    look++;
                    nextLook = t + 0.5f;
                }
                if (!pigSpoke && t > 1.0f && Sounds.PigVoice != null)
                {
                    pigSpoke = true;
                    eaters[1].M.Voice.PlayOneShot(Sounds.PigVoice, 0.9f);
                }
                if (!yangSpoke && t > 1.6f && Sounds.YangVoices.Count > 0)
                {
                    yangSpoke = true;
                    eaters[2].M.Voice.PlayOneShot(Sounds.YangVoices[Random.Range(0, Sounds.YangVoices.Count)], 0.9f);
                }
                Vector3 breathe = new Vector3(0f, Mathf.Sin(t * 5f) * 0.006f, 0f);
                cam.SetPositionAndRotation(eye + breathe, Quaternion.Slerp(cam.rotation, gaze, 1f - Mathf.Exp(-3.5f * Time.deltaTime)));
                yield return null;
            }

            // ---- they stand over you. Quiet.
            for (int i = 0; i < eaters.Count; i++)
            {
                Eater e = eaters[i];
                e.M.StopScripted();
                e.M.transform.SetPositionAndRotation(e.Final, Quaternion.Euler(0f, e.Yaw, 0f));
                eaters[i] = e;
            }
            if (jeong.M.Voice != null) jeong.M.Voice.Stop();
            Quaternion up = Quaternion.LookRotation(Vector3.Lerp(Vector3.up, Vector3.forward, 0.25f), Vector3.forward);
            for (t = 0f; t < 1.3f; t += Time.deltaTime)
            {
                p.Fear = 1f;
                for (int i = 0; i < eaters.Count; i++) Pose(eaters[i], Smooth(t / 1.3f) * (eaters[i].Crawler ? 6f : 16f), 0f);
                cam.SetPositionAndRotation(eye, Quaternion.Slerp(cam.rotation, up, 1f - Mathf.Exp(-2.5f * Time.deltaTime)));
                yield return null;
            }

            // ---- all at once
            float attack = 0f, nextLunge = 0f, shake = 0f;
            Vector3 drag = Vector3.zero;
            int k = 0;
            int[] first = { 3, 1, 4, 2 };   // the crawler takes a leg, then the rest
            const float len = 3.6f;
            while (attack < len)
            {
                attack += Time.deltaTime;
                float u = attack / len;
                p.Fear = 1f - u;
                p.Dying = Mathf.Lerp(0.05f, 0.85f, u);
                PostFx.Death = Mathf.Lerp(0.15f, 0.8f, u);
                if (attack >= nextLunge)
                {
                    int i = k < first.Length ? first[k] : Random.Range(1, eaters.Count);
                    k++;
                    Eater e = eaters[i];
                    e.LungeAt = attack;
                    eaters[i] = e;
                    nextLunge = attack + Mathf.Lerp(0.42f, 0.16f, u) * Random.Range(0.8f, 1.2f);
                    shake = 1f;
                    drag += e.Dir * -(e.Crawler ? 0.09f : 0.035f);   // pulled towards it
                    drag = Vector3.ClampMagnitude(drag, 0.35f);
                    gaze = Quaternion.LookRotation(e.M.HeadPos - eye, Vector3.forward);
                    p.FlashHurt();
                    if (e.Crawler && k == 1) Sfx.Play2D("grab", 1f);
                    Sfx.Play2D("crunch", Mathf.Lerp(1f, 0.75f, u), Random.Range(0.85f, 1.1f));
                    if (Random.value < 0.55f) Sfx.Play2D("hurt", Mathf.Lerp(0.9f, 0.3f, u), Random.Range(0.8f, 1f));
                    if (Random.value < 0.3f) Sfx.Play2D("splat", 0.6f, Random.Range(0.8f, 1.1f));
                }
                for (int i = 0; i < eaters.Count; i++)
                {
                    Eater e = eaters[i];
                    Pose(e, e.Crawler ? 6f : 16f, Pulse(attack - e.LungeAt));
                }
                shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 3.5f);
                Vector3 jitter = Random.insideUnitSphere * 0.03f * shake;
                Quaternion jolt = Quaternion.Euler(Random.Range(-6f, 6f) * shake, Random.Range(-6f, 6f) * shake, Random.Range(-10f, 10f) * shake);
                cam.SetPositionAndRotation(eye + drag + jitter, Quaternion.Slerp(cam.rotation, gaze, 1f - Mathf.Exp(-9f * Time.deltaTime)) * jolt);
                yield return null;
            }

            // ---- the owner, last, face first
            Eater o = eaters[0];
            Sfx.Play2D("stinger", 0.7f, 0.8f);
            if (o.M.Voice != null && o.M.Voice.clip != null) o.M.Voice.Play();
            for (t = 0f; t < 0.55f; t += Time.deltaTime)
            {
                float a = Smooth(t / 0.55f);
                o.M.transform.SetPositionAndRotation(o.Final + o.Dir * (0.35f * a), Quaternion.Euler(16f + 34f * a, o.Yaw, 0f));
                Quaternion faceIt = Quaternion.LookRotation(o.M.HeadPos - eye, Vector3.forward);
                cam.SetPositionAndRotation(eye + drag + Random.insideUnitSphere * 0.01f, Quaternion.Slerp(cam.rotation, faceIt, 1f - Mathf.Exp(-12f * Time.deltaTime)));
                p.Dying = Mathf.Lerp(0.85f, 0.95f, a);
                yield return null;
            }
            // cut
            g.Ui.FadeTo(1f, 0.04f);
            if (o.M.Voice != null) o.M.Voice.Stop();
            Sfx.Play2D("crunch", 1f, 0.8f);
            Sfx.Play2D("final", 1f);
            p.Dying = 1f;
            PostFx.Death = 1f;
            yield return new WaitForSeconds(6.5f);
            Object.Destroy(glowGo);
        }

        /// <summary>Leaning over you (<paramref name="lean"/> degrees), plus a lunge in towards your face.</summary>
        private static void Pose(Eater e, float lean, float lunge)
        {
            Vector3 pos = e.Final + e.Dir * (e.Reach * lunge);
            float pitch = lean + lunge * (e.Crawler ? 10f : 30f);
            e.M.transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, e.Yaw, 0f));
        }
    }
}
