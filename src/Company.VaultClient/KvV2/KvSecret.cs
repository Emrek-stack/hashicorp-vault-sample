namespace Company.VaultClient.KvV2;

public sealed record KvSecret<T>(T? Data, int Version);
