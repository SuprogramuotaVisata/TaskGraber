// LiteDB BsonMapper.Global nėra saugus lygiagrečiam pirmam tipų registravimui,
// o testai dalijasi failų užraktais — todėl testai vykdomi nuosekliai.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
