namespace OpenKoqis.Shared.Kernel;

/// <summary>
/// An entity identifier with its own type, so ids of different entities cannot be mixed up or compared.
/// The <c>default</c> value is never a valid id of a live entity. This is the constraint <see cref="Entity{TId}"/>
/// relies on; id types implement <see cref="IEntityId{TSelf, TValue}"/>.
/// </summary>
/// <typeparam name="TSelf">The implementing id type.</typeparam>
public interface IEntityId<TSelf> : IEquatable<TSelf> where TSelf : struct, IEntityId<TSelf>;

/// <summary>
/// An <see cref="IEntityId{TSelf}"/> backed by a single <typeparamref name="TValue"/>, such as a
/// <see cref="Guid"/>, a number or a string.
/// </summary>
/// <typeparam name="TSelf">The implementing id type.</typeparam>
/// <typeparam name="TValue">The underlying value type.</typeparam>
public interface IEntityId<TSelf, TValue> : IEntityId<TSelf>
    where TSelf : struct, IEntityId<TSelf, TValue>
    where TValue : IEquatable<TValue>
{
    /// <summary>
    /// The underlying identifier value.
    /// </summary>
    TValue Value { get; }
}
