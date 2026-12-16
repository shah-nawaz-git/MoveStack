using System.Reflection;
using MoveStack.Domain.Entities;
using Xunit;

namespace MoveStack.Domain.Tests;

public sealed class DomainEntityTests
{
    [Fact]
    public void DomainEntitiesAreMutablePersistenceAgnosticObjects()
    {
        var entityTypes = new[]
        {
            typeof(CargoSpace),
            typeof(GuestSession),
            typeof(ItemType),
            typeof(LoadingProgress),
            typeof(OptimizationJob),
            typeof(Plan),
            typeof(Project),
            typeof(ShareLink)
        };

        foreach (var entityType in entityTypes)
        {
            var entity = Activator.CreateInstance(entityType)
                ?? throw new InvalidOperationException($"Could not create {entityType.Name}.");
            foreach (var property in entityType.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                         .Where(property => property.CanRead && property.CanWrite))
            {
                var value = SampleValue(property.PropertyType);
                property.SetValue(entity, value);
                Assert.Equal(value, property.GetValue(entity));
            }
        }
    }

    [Fact]
    public void NewIdentifiersUseGuidVersionSeven()
    {
        Assert.Equal(7, Identifiers.NewId().Version);
    }

    private static object? SampleValue(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null)
        {
            return SampleValue(underlying);
        }

        if (type == typeof(Guid))
        {
            return Guid.CreateVersion7();
        }

        if (type == typeof(string))
        {
            return "value";
        }

        if (type == typeof(DateTime))
        {
            return new DateTime(2026, 10, 3, 0, 0, 0, DateTimeKind.Utc);
        }

        if (type == typeof(int))
        {
            return 42;
        }

        if (type == typeof(long))
        {
            return 42L;
        }

        if (type == typeof(bool))
        {
            return true;
        }

        if (type.IsEnum)
        {
            return Enum.GetValues(type).GetValue(0);
        }

        if (type == typeof(CargoSpace))
        {
            return new CargoSpace();
        }

        if (type == typeof(List<ItemType>))
        {
            return new List<ItemType>();
        }

        if (type == typeof(ICollection<Project>))
        {
            return new List<Project>();
        }

        throw new InvalidOperationException($"No sample value exists for {type.Name}.");
    }
}
