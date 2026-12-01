using UnityEngine;

[RequireComponent(typeof(SphereCollider))]
public class PlunderPickup : MonoBehaviour
{
    public enum DropType
    {
        BioOrgan_Vitality,
        CyberGraft_Kinetic,
        RunicTech_Core
    }

    [Header("Harvest Payload")]
    public DropType dropType = DropType.CyberGraft_Kinetic;
    public float bonusMaxHp = 15f;
    public float bonusSpeedMult = 0.05f;
    public float bonusDamageMult = 0.06f;
    public float bobSpeed = 3f;
    public float bobHeight = 0.2f;

    private Vector3 _startPos;

    private void Awake()
    {
        _startPos = transform.position;
        SphereCollider col = GetComponent<SphereCollider>();
        col.isTrigger = true;
        col.radius = Mathf.Max(col.radius, 1.2f);
    }

    private void Update()
    {
        float yOffset = Mathf.Sin(Time.time * bobSpeed) * bobHeight;
        transform.position = new Vector3(_startPos.x, _startPos.y + yOffset, _startPos.z);
    }

    private void OnTriggerEnter(Collider other)
    {
        PlayerStats stats = other.GetComponentInParent<PlayerStats>();
        if (stats == null) return;

        stats.ApplyHarvestDrop(dropType, bonusMaxHp, bonusSpeedMult, bonusDamageMult);
        Destroy(gameObject);
    }
}