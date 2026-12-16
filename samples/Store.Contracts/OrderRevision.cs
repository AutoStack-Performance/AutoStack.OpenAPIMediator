namespace Store.Contracts;

// Existing wire values stay stable independently of the declaration order.
public enum OrderRevision
{
    Current = 2,
    Original = 0,
    Previous = 1
}
