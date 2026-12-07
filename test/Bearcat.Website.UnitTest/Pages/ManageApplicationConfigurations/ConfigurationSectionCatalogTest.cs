using System.Reflection;
using Bearcat.Abstractions.Configurations;
using Bearcat.Domain.Configurations;
using Bearcat.Website.Pages.ManageApplicationConfigurations.Sections;
using Shouldly;

namespace Bearcat.Website.UnitTest.Pages.ManageApplicationConfigurations;

public class ConfigurationSectionCatalogTest
{
    [Test]
    public void GetAppearanceAndGetPosition_EveryApplicationConfiguration_AreDefined()
    {
        // Arrange
        var configurationKeys = typeof(PostQueueConfiguration)
            .Assembly.GetTypes()
            .Select(type => type.GetCustomAttribute<ApplicationConfigurationAttribute>())
            .OfType<ApplicationConfigurationAttribute>()
            .Select(attribute => attribute.Key)
            .ToList();

        // Act
        var keysMissingInCatalog = configurationKeys
            .Where(key => !IsDefinedInCatalog(key))
            .ToList();

        // Assert
        configurationKeys.ShouldNotBeEmpty();
        keysMissingInCatalog.ShouldBeEmpty();
    }

    private static bool IsDefinedInCatalog(string configurationKey)
    {
        try
        {
            ConfigurationSectionCatalog.GetAppearance(configurationKey);
            ConfigurationSectionCatalog.GetPosition(configurationKey);

            return true;
        }
        catch (KeyNotFoundException)
        {
            return false;
        }
    }
}
