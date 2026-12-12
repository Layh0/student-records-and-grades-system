using Xunit;

namespace StudentRecords.Tests;

/// <summary>Все тесты с PostgreSQL используют одну базу и выполняются последовательно.</summary>
[CollectionDefinition("PostgreSQL", DisableParallelization = true)]
public sealed class PostgreSqlCollection;
