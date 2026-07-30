using UnityEngine;

public class TornadoHitboxRelay : MonoBehaviour
{
    Tornado owner;

    public void Configure(Tornado tornado)
    {
        owner = tornado;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        owner?.HandleHitboxEnter(other);
    }

    void OnTriggerStay2D(Collider2D other)
    {
        owner?.HandleHitboxStay(other);
    }

    void OnTriggerExit2D(Collider2D other)
    {
        owner?.HandleHitboxExit(other);
    }

    void OnCollisionEnter2D(Collision2D collision)
    {
        owner?.HandleHitboxEnter(collision.collider);
    }

    void OnCollisionStay2D(Collision2D collision)
    {
        owner?.HandleHitboxStay(collision.collider);
    }

    void OnCollisionExit2D(Collision2D collision)
    {
        owner?.HandleHitboxExit(collision.collider);
    }
}
