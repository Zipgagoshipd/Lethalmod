using UnityEngine;
using UnityEngine.AI;

namespace JeongHouse
{
    /// <summary>Basement rats. Jeongmonster hunts them; after eating one it gives birth.</summary>
    internal class Rat : MonoBehaviour
    {
        public static readonly System.Collections.Generic.List<Rat> All = new System.Collections.Generic.List<Rat>();
        private NavMeshAgent _agent;
        private float _next, _nextSqueak;
        private bool _caught;
        private Transform _body;

        public static Rat Spawn(Vector3 pos)
        {
            if (!NavMesh.SamplePosition(pos, out NavMeshHit hit, 2f, NavMesh.AllAreas)) return null;
            var go = new GameObject("Rat");
            go.transform.position = hit.position;
            var r = go.AddComponent<Rat>();
            r.Build();
            return r;
        }

        private static Mesh _sphere;
        private static Material _fur, _tail;

        private void Build()
        {
            if (_sphere == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
                _fur = Mats.Plain("rat_fur", new Color(0.16f, 0.13f, 0.11f), 0.15f);
                _tail = Mats.Plain("rat_tail", new Color(0.55f, 0.4f, 0.38f), 0.35f);
            }
            _body = new GameObject("Body").transform;
            _body.SetParent(transform, false);
            Part(_body, new Vector3(0f, 0.05f, 0f), new Vector3(0.09f, 0.075f, 0.18f), _fur);
            Part(_body, new Vector3(0f, 0.055f, 0.1f), new Vector3(0.06f, 0.055f, 0.08f), _fur);
            Part(_body, new Vector3(0f, 0.03f, -0.17f), new Vector3(0.012f, 0.012f, 0.16f), _tail);
            _agent = gameObject.AddComponent<NavMeshAgent>();
            _agent.radius = 0.08f;
            _agent.height = 0.12f;
            _agent.speed = 1.6f;
            _agent.acceleration = 20f;
            _agent.angularSpeed = 720f;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        }

        private static void Part(Transform parent, Vector3 pos, Vector3 scale, Material m)
        {
            var g = new GameObject("p");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            g.AddComponent<MeshFilter>().sharedMesh = _sphere;
            g.AddComponent<MeshRenderer>().sharedMaterial = m;
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void Update()
        {
            if (_caught || Game.Paused) return;
            if (Time.time >= _next && _agent.isOnNavMesh)
            {
                _next = Time.time + Random.Range(1.5f, 5f);
                Vector3 p = transform.position + Random.insideUnitSphere * 5f;
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - transform.position.y) < 1f)
                    _agent.SetDestination(hit.position);
            }
            if (Time.time >= _nextSqueak)
            {
                _nextSqueak = Time.time + Random.Range(6f, 20f);
                Sfx.Play("rat", transform.position, 0.5f, Random.Range(0.9f, 1.3f), 10f);
            }
            _body.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(Time.time * 18f)) * 0.008f * (_agent.velocity.magnitude > 0.1f ? 1f : 0f), 0f);
        }

        public void Caught(Transform hand)
        {
            _caught = true;
            if (_agent != null) _agent.enabled = false;
            transform.SetParent(hand, true);
            transform.localPosition = new Vector3(0f, -0.06f, 0.05f);
            Sfx.Play("rat", transform.position, 1f, 1.5f);
        }

        public static Rat Nearest(Vector3 p, float range)
        {
            Rat best = null;
            float bd = range;
            foreach (Rat r in All)
            {
                if (r == null || r._caught) continue;
                float d = Vector3.Distance(r.transform.position, p);
                if (d < bd)
                {
                    bd = d;
                    best = r;
                }
            }
            return best;
        }
    }
}
