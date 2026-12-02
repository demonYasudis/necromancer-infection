using System;
using UnityEngine;

namespace NecromancerInfection
{
    [RequireComponent(typeof(UnitCombat))]
    [RequireComponent(typeof(DarkEnergy))]
    [DisallowMultipleComponent]
    public sealed class Necromancer : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float moveSpeed = 2;
        private UnitCombat combat;

        private Transform[] route = Array.Empty<Transform>();
        private int nextWaypoint;
        private double movementRemainder;
        private HordeFormation horde;
        internal HordeFormation Horde => horde ??= new HordeFormation(this);

        public UnitCombat Combat => combat ? combat : combat = GetComponent<UnitCombat>();
        public DarkEnergy Energy => GetComponent<DarkEnergy>();
        public int MaxHealth => Combat.MaxHealth;
        public float CurrentHealth => Combat.CurrentHealth;
        public float MoveSpeed => moveSpeed;
        public bool HasArrived => route.Length > 0 && nextWaypoint == route.Length;
        public Vector3 TravelDirection
        {
            get
            {
                for (int i = nextWaypoint; i < route.Length; i++)
                {
                    if (!route[i]) continue;
                    var direction = Vector3.ProjectOnPlane(route[i].position - transform.position, Vector3.up);
                    if (direction.sqrMagnitude > .0001f) return direction.normalized;
                }
                return transform.forward;
            }
        }

        public void BeginRoute(Vector3 startPosition, Transform[] waypoints)
        {
            if (waypoints == null || waypoints.Length == 0 || Array.Exists(waypoints, point => point == null))
                throw new ArgumentException("The necromancer requires a non-empty route without missing waypoints.", nameof(waypoints));

            route = (Transform[])waypoints.Clone();
            nextWaypoint = 0;
            movementRemainder = 0;
            transform.position = startPosition;
        }

        private void Update()
        {
            if (!Combat.IsAlive || Time.deltaTime <= 0) return;
            double remainingDistance = moveSpeed * (double)Time.deltaTime + movementRemainder;
            movementRemainder = 0;
            // Consume the frame's distance across corners, including on slow frames.
            for (int visited = 0; visited < route.Length && nextWaypoint < route.Length; visited++)
            {
                if (route[nextWaypoint] == null)
                {
                    Debug.LogError("A necromancer route waypoint was removed during movement.", this);
                    enabled = false;
                    return;
                }

                Vector3 target = route[nextWaypoint].position;
                target.y = transform.position.y;
                Vector3 direction = target - transform.position;
                float distance = direction.magnitude;
                if (distance > 0.0001f)
                    transform.rotation = Quaternion.LookRotation(direction);

                if (distance > remainingDistance)
                {
                    // Carry sub-float position rounding into the next frame on long roads.
                    Vector3 previous = transform.position;
                    transform.position = Vector3.MoveTowards(previous, target, (float)remainingDistance);
                    movementRemainder = remainingDistance - Vector3.Distance(previous, transform.position);
                    return;
                }

                transform.position = target;
                remainingDistance -= distance;
                nextWaypoint++;
            }
        }

        private void OnValidate()
        {
            moveSpeed = Mathf.Max(0.01f, moveSpeed);
        }
    }
}
