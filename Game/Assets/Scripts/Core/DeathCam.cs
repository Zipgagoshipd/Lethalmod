using System.Collections;
using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// How the player goes down. Not a canned tween: the body is a stick standing on its feet that topples under
    /// gravity. The blow decides which way and how hard (a ram throws you backwards off your feet, an arrow folds
    /// the knees, the crawler pulls the legs out towards itself, the dance spins you until the legs go). The head
    /// lags behind the body, hits the floor, bounces, rolls to one side; then, lying still, the eyes find whatever
    /// did it while the colour, the breath and the heartbeat go.
    /// </summary>
    internal static class DeathCam
    {
        private static float Smooth(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }

        private static Vector3 Flat(Vector3 v, Vector3 fallback)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : fallback;
        }

        private static float Floor(Vector3 eye, float fallback)
        {
            return Physics.Raycast(eye, Vector3.down, out RaycastHit h, 3f, Layers.Solid, QueryTriggerInteraction.Ignore) ? h.point.y : fallback;
        }

        /// <param name="pulled">dragged out of a hiding place first: flung down beside the monster, not through it</param>
        /// <summary>
        /// On the floor the head rolls to one side about the body's long axis: as far as it takes for the eyes to end up
        /// looking along the floor, a little upwards (never into the boards or straight at the ceiling), towards it if it can.
        /// </summary>
        private static float HeadRoll(Vector3 forward, Vector3 bodyAxis, Vector3 toBy)
        {
            float best = 0f, bestScore = float.MinValue;
            for (int a = -90; a <= 90; a += 5)
            {
                Vector3 f = Quaternion.AngleAxis(a, bodyAxis) * forward;
                float score = -Mathf.Abs(f.y - 0.3f) + 0.25f * Vector3.Dot(f, toBy) - Mathf.Abs(a) * 0.002f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = a;
                }
            }
            return best;
        }

        /// <summary>Moves the feet along the floor, stopping short of walls and furniture (and inside the house).</summary>
        private static Vector3 SlideFeet(Vector3 feet, Vector3 move)
        {
            float d = move.magnitude;
            if (d < 1e-5f) return feet;
            Vector3 from = feet + Vector3.up * 0.35f;
            if (Physics.SphereCast(from, 0.22f, move / d, out RaycastHit h, d + 0.02f, Layers.Solid, QueryTriggerInteraction.Ignore))
                d = Mathf.Max(0f, h.distance - 0.02f);
            Vector3 next = feet + move.normalized * d;
            return Player.InsideHouse(next) ? next : feet;
        }

        public static IEnumerator Fall(Player p, string cause, Monster by, bool pulled)
        {
            Transform cam = p.Cam.transform;
            Vector3 eye = cam.position;
            Quaternion rot0 = cam.rotation;
            float floor = Floor(eye + Vector3.up * 0.05f, p.transform.position.y);
            float L0 = Mathf.Max(0.25f, eye.y - floor);
            Vector3 fwd = Flat(rot0 * Vector3.forward, p.transform.forward);
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 hit = Flat(p.LastHitDir, -fwd);
            Vector3 toBy = by != null ? Flat(by.transform.position - eye, -hit) : -hit;
            float side = Random.value < 0.5f ? -1f : 1f;

            // how this one goes down
            Vector3 fallDir = hit, slideDir = hit;
            float w = 1.2f, slide = 0f, buckleTo = L0, buckleTime = 0f, spin = 0f, spinTime = 1f, kick = 0f, drag = 0f;
            switch (cause)
            {
                case "pig":       // rammed: thrown backwards off the feet
                    w = 2.6f;
                    slide = 2.6f;
                    kick = 10f;
                    break;
                case "jeong":     // shoved over
                    w = 1.9f;
                    slide = 1.5f;
                    kick = 7f;
                    break;
                case "arrow":     // the head snaps back, the knees go, the body folds sideways
                    fallDir = (hit + right * (side * 1.4f)).normalized;
                    w = 0.2f;
                    kick = 12f;
                    buckleTo = Mathf.Min(L0, 0.95f);
                    buckleTime = 0.45f;
                    break;
                case "jw":        // the legs pulled out from under you, towards it; then it drags you
                    slideDir = toBy;
                    fallDir = -toBy;
                    slide = 2.4f;
                    w = 3.2f;
                    drag = 0.55f;
                    kick = 6f;
                    break;
                case "chichi":    // spun round until the legs give
                    fallDir = right * side;
                    w = 0.5f;
                    spin = 300f * side;
                    spinTime = 1.2f;
                    buckleTo = Mathf.Min(L0, 1.15f);
                    buckleTime = 1.1f;
                    break;
                default:          // the knees give
                    fallDir = (fwd + right * side).normalized;
                    w = 0.4f;
                    buckleTo = Mathf.Min(L0, 1.0f);
                    buckleTime = 0.55f;
                    break;
            }
            if (pulled && cause != "chichi")
            {
                fallDir = hit;
                slideDir = hit;
            }

            float pitch0 = -Mathf.Asin(Mathf.Clamp((rot0 * Vector3.forward).y, -1f, 1f)) * Mathf.Rad2Deg;
            float yaw0 = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            float theta = 0.03f, t = 0f, landed = -1f, shake = 0f, roll = 0f, w0 = w;
            int bounces = 0;
            Vector3 feet = new Vector3(eye.x, floor, eye.z);
            Vector3 prevEye = eye;
            Sfx.Play2D("gasp", 0.5f, Random.Range(0.85f, 1f));

            while (t < 4f)
            {
                float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
                t += dt;
                float L = buckleTime > 0f ? Mathf.Lerp(L0, buckleTo, Smooth(t / buckleTime)) : L0;
                float thetaMax = Mathf.Acos(Mathf.Clamp(0.11f / L, 0f, 0.99f));
                if (landed < 0f)
                {
                    if (buckleTime > 0f && t < buckleTime * 0.7f) theta += 0.06f * dt;    // still sagging at the knees
                    else
                    {
                        if (w0 >= 0f)
                        {
                            w = w0;
                            w0 = -1f;
                        }
                        w += 1.5f * 9.81f / L * Mathf.Sin(theta) * dt;                     // a felled stick
                        theta += w * dt;
                    }
                    if (theta >= thetaMax)
                    {
                        theta = thetaMax;
                        landed = t;
                        w = -w * 0.22f;
                        shake = 0.05f;
                        Sfx.Play2D("body_fall", 1f, Random.Range(0.9f, 1.05f));
                        p.FlashHurt();
                    }
                }
                else
                {
                    // a bounce or two, then still
                    w += (1.5f * 9.81f / L * Mathf.Sin(theta) - w * 3f) * dt;
                    theta += w * dt;
                    if (theta >= thetaMax)
                    {
                        theta = thetaMax;
                        if (bounces < 2 && Mathf.Abs(w) > 0.4f)
                        {
                            bounces++;
                            w = -w * 0.3f;
                            Sfx.Play2D("body_fall", 0.3f, 1.25f);
                        }
                        else w = 0f;
                    }
                }

                // the feet: swept or sliding, friction stops them; the crawler then drags the body in jerks
                feet = SlideFeet(feet, slideDir * (slide * dt));
                slide = Mathf.Max(0f, slide - 7f * dt);
                if (landed >= 0f && drag > 0f)
                {
                    float since = t - landed - 0.25f;
                    if (since > 0f && since < 0.8f)
                    {
                        float jerk = Mathf.Max(0f, Mathf.Sin(since * Mathf.PI * 3.75f));
                        feet = SlideFeet(feet, toBy * (drag / 0.8f * 2f * jerk * dt));
                        shake = Mathf.Max(shake, 0.012f * jerk);
                    }
                }

                Vector3 up = Mathf.Cos(theta) * Vector3.up + Mathf.Sin(theta) * fallDir;
                Vector3 newEye = feet + up * L;
                if (newEye.y < floor + 0.1f) newEye.y = floor + 0.1f;
                // the head never goes through a wall: against one the body slides down it instead
                if (Physics.Linecast(prevEye, newEye, out RaycastHit wall, Layers.Solid, QueryTriggerInteraction.Ignore))
                {
                    newEye = wall.point + wall.normal * 0.12f;
                    feet = newEye - up * L;
                    feet.y = floor;
                }

                float lag = Mathf.Clamp(-w * 0.07f, -0.35f, 0.35f);                         // the head lags the body
                Vector3 upHead = Mathf.Cos(theta + lag) * Vector3.up + Mathf.Sin(theta + lag) * fallDir;
                float spun = spin != 0f ? spin * Smooth(t / spinTime) : 0f;
                Quaternion r = Quaternion.FromToRotation(Vector3.up, upHead) *
                               Quaternion.Euler(Mathf.Lerp(pitch0, 0f, Smooth(t / 0.5f)), yaw0 + spun, 0f);
                r *= Quaternion.Euler(-kick * Mathf.Exp(-t * 7f) * Mathf.Clamp01(t * 30f), 0f, 0f);   // the blow snaps the head
                if (landed >= 0f)
                {
                    if (t - landed < 0.02f) roll = HeadRoll(r * Vector3.forward, upHead, toBy);
                    r = Quaternion.AngleAxis(roll * Smooth((t - landed) / 0.7f), upHead) * r;
                }
                shake = Mathf.MoveTowards(shake, 0f, dt * 0.12f);
                p.transform.position = feet;          // the body first: the camera hangs under it
                cam.SetPositionAndRotation(newEye + Random.insideUnitSphere * shake, r);
                prevEye = newEye;
                p.Dying = landed < 0f ? Mathf.Min(0.35f, 0.12f + t * 0.2f) : 0.4f;
                PostFx.Death = landed < 0f ? Mathf.Min(0.25f, t * 0.2f) : Mathf.Lerp(0.25f, 0.35f, Smooth((t - landed) / 0.8f));
                if (landed >= 0f && t - landed > 0.9f && Mathf.Abs(w) < 0.05f) break;
                yield return null;
            }

            // lying there: the eyes find it; the colour, the breath and the heartbeat go
            Quaternion lying = cam.rotation;
            Vector3 lyingEye = cam.position;
            Quaternion gaze = lying;
            if (by != null)
            {
                Vector3 head = by.HeadPos;
                Vector3 d = head - lyingEye;
                if (d.magnitude < 9f && !Physics.Linecast(lyingEye, head, Layers.Solid, QueryTriggerInteraction.Ignore))
                    gaze = Quaternion.LookRotation(d, lying * Vector3.up);
            }
            bool faded = false, lastBreath = false;
            const float lie = 3.2f;
            for (float t2 = 0f; t2 < lie; t2 += Time.deltaTime)
            {
                float k = t2 / lie;
                float look = Smooth((t2 - 0.3f) / 1.4f) * 0.85f;
                float breath = Mathf.Sin(t2 * Mathf.Lerp(3.2f, 1.2f, k)) * 0.004f * (1f - k);
                cam.SetPositionAndRotation(lyingEye + Vector3.up * breath, Quaternion.Slerp(lying, gaze, look));
                p.Dying = Mathf.Lerp(0.45f, 1f, k);
                PostFx.Death = Mathf.Lerp(0.35f, 1f, Smooth(k));
                if (!lastBreath && t2 > 0.7f)
                {
                    lastBreath = true;
                    Sfx.Play2D("gasp", 0.35f, 0.75f);
                }
                if (!faded && t2 > 1.4f)
                {
                    faded = true;
                    Game.I.Ui.FadeTo(1f, 1.7f);
                }
                yield return null;
            }
        }

        /// <summary>
        /// The end of the carry (the carry camera itself is the monster's: the bites, then the head lolling back).
        /// Here the colour, the heartbeat and the light go while it keeps eating.
        /// </summary>
        public static IEnumerator Eaten(Player p)
        {
            Sfx.Play2D("gasp", 0.45f, 0.7f);
            float nextCrunch = 0.25f, vol = 1f;
            bool faded = false;
            const float len = 3.4f;
            for (float t = 0f; t < len; t += Time.deltaTime)
            {
                float k = t / len;
                p.Dying = Mathf.Lerp(0.3f, 1f, k);
                PostFx.Death = Smooth(k * 1.4f);
                if (t >= nextCrunch && vol > 0.2f)
                {
                    Sfx.Play2D("crunch", vol, Random.Range(0.85f, 1.05f));
                    vol *= 0.78f;
                    nextCrunch = t + Random.Range(0.3f, 0.42f);
                }
                if (!faded && t > 0.9f)
                {
                    faded = true;
                    Game.I.Ui.FadeTo(1f, 2f);
                }
                yield return null;
            }
        }
    }
}
