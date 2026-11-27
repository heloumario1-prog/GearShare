using GearShare.Admin.Controllers;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Admin.Services;
using GearShare.Admin.Services.Messaging;
using GearShare.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class CatalogueTests(SqlFixture sql)
    : IClassFixture<SqlFixture>
{
    private static EquipmentCategoriesController Categories(
        ApplicationDbContext db)
    {
        var controller = new EquipmentCategoriesController(
            db,
            NullLogger<EquipmentCategoriesController>.Instance,
            new CatalogueEventService(db));

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };

        controller.TempData = new TempDataDictionary(
            controller.HttpContext,
            new MemoryTempData());

        return controller;
    }

    private static EquipmentsController Equipments(
        ApplicationDbContext db)
    {
        var controller = new EquipmentsController(
            db,
            new EquipmentAvailabilityService(db),
            NullLogger<EquipmentsController>.Instance,
            new CatalogueEventService(db));

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };

        controller.TempData = new TempDataDictionary(
            controller.HttpContext,
            new MemoryTempData());

        return controller;
    }

    private async Task<EquipmentCategory> CreateTestCategoryAsync()
    {
        var category = new EquipmentCategory
        {
            Id = Guid.NewGuid(),
            Name = Guid.NewGuid().ToString("N"),
            IsActive = true,
            Revision = 1,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        await using var db = sql.Context();

        db.EquipmentCategories.Add(category);

        await db.SaveChangesAsync();

        return category;
    }

    private static async Task<List<MessageEnvelope<EquipmentUpserted>>>
        GetEquipmentEventsAsync(
            ApplicationDbContext db,
            Guid equipmentId)
    {
        var messages = await db.OutboxMessages
            .Where(m => m.MessageType == MessageTypes.EquipmentUpserted)
            .ToListAsync();

        return messages
            .Select(m => MessagingJson
                .DeserializeEnvelope<EquipmentUpserted>(m.PayloadJson))
            .Where(e => e.Payload.EquipmentId == equipmentId)
            .ToList();
    }

    // =====================================================
    // CATEGORY TESTS
    // =====================================================

    [Fact]
    public async Task Create_category_queues_outbox_message()
    {
        var category = new EquipmentCategory
        {
            Name = Guid.NewGuid().ToString("N"),
            Description = "Catalogue test category",
            IsActive = true
        };

        await using (var db = sql.Context())
        {
            var controller = Categories(db);

            var result = await controller.Create(category);

            Assert.IsType<RedirectToActionResult>(result);
        }

        await using var check = sql.Context();

        var saved = await check.EquipmentCategories
            .SingleAsync(c => c.Id == category.Id);

        Assert.Equal(1L, saved.Revision);
        Assert.True(saved.IsActive);

        var messages = await check.OutboxMessages
            .Where(m => m.MessageType == MessageTypes.CategoryUpserted)
            .ToListAsync();

        var message = Assert.Single(messages, m =>
            MessagingJson.DeserializeEnvelope<CategoryUpserted>(m.PayloadJson).Payload.CategoryId == category.Id);

        var envelope = MessagingJson
            .DeserializeEnvelope<CategoryUpserted>(message.PayloadJson);

        Assert.Equal(category.Id, envelope.Payload.CategoryId);
        Assert.Equal(category.Name, envelope.Payload.Name);
        Assert.Equal(category.Description, envelope.Payload.Description);
        Assert.Equal(1L, envelope.Payload.Revision);
        Assert.True(envelope.Payload.IsActive);

        Assert.Equal(message.MessageId, envelope.MessageId);
        Assert.Equal(message.CorrelationId, envelope.CorrelationId);
        Assert.Equal(RoutingKeys.CategoryUpserted, message.RoutingKey);
        Assert.Equal(RabbitMqTopology.EventsExchange, message.Exchange);
        Assert.Null(message.PublishedAtUtc);
    }

    [Fact]
    public async Task Edit_category_increments_revision_and_queues_event()
    {
        var category = new EquipmentCategory
        {
            Id = Guid.NewGuid(),
            Name = Guid.NewGuid().ToString("N"),
            IsActive = true,
            Revision = 1
        };

        await using (var db = sql.Context())
        {
            db.EquipmentCategories.Add(category);

            await db.SaveChangesAsync();
        }

        category.Description = "Updated description";

        await using (var db = sql.Context())
        {
            var controller = Categories(db);

            var result = await controller.Edit(
                category.Id,
                category);

            Assert.IsType<RedirectToActionResult>(result);
        }

        await using var check = sql.Context();

        var saved = await check.EquipmentCategories
            .SingleAsync(c => c.Id == category.Id);

        Assert.Equal(2L, saved.Revision);
        Assert.Equal("Updated description", saved.Description);

        var messages = await check.OutboxMessages
            .Where(m => m.MessageType == MessageTypes.CategoryUpserted)
            .ToListAsync();

        var envelope = MessagingJson.DeserializeEnvelope<CategoryUpserted>(Assert.Single(messages, m =>
            MessagingJson.DeserializeEnvelope<CategoryUpserted>(m.PayloadJson).Payload.CategoryId == category.Id).PayloadJson);

        Assert.Equal(2L, envelope.Payload.Revision);
        Assert.Equal(saved.Description, envelope.Payload.Description);
        Assert.Equal(saved.UpdatedAtUtc, envelope.Payload.UpdatedAtUtc);
    }

    [Fact]
    public async Task Deactivate_category_preserves_record_and_queues_event()
    {
        var category = new EquipmentCategory
        {
            Id = Guid.NewGuid(),
            Name = Guid.NewGuid().ToString("N"),
            IsActive = true,
            Revision = 1
        };

        await using (var db = sql.Context())
        {
            db.EquipmentCategories.Add(category);

            await db.SaveChangesAsync();
        }

        await using (var db = sql.Context())
        {
            var controller = Categories(db);

            var result = await controller.DeleteConfirmed(category.Id);

            Assert.IsType<RedirectToActionResult>(result);
        }

        await using var check = sql.Context();

        var saved = await check.EquipmentCategories
            .SingleAsync(c => c.Id == category.Id);

        Assert.False(saved.IsActive);
        Assert.Equal(2L, saved.Revision);

        var messages = await check.OutboxMessages
            .Where(m => m.MessageType == MessageTypes.CategoryUpserted)
            .ToListAsync();

        var envelope = MessagingJson.DeserializeEnvelope<CategoryUpserted>(Assert.Single(messages, m =>
            MessagingJson.DeserializeEnvelope<CategoryUpserted>(m.PayloadJson).Payload.CategoryId == category.Id).PayloadJson);

        Assert.False(envelope.Payload.IsActive);
        Assert.Equal(2L, envelope.Payload.Revision);
    }

    // =====================================================
    // EQUIPMENT TESTS
    // =====================================================

    [Fact]
    public async Task Create_equipment_queues_outbox_message()
    {
        var category = await CreateTestCategoryAsync();

        var equipment = new Equipment
        {
            SKU = Guid.NewGuid().ToString("N").ToUpperInvariant(),
            Name = "Test Camera",
            Description = "Camera for catalogue testing",
            CategoryId = category.Id,
            DailyPrice = 30m,
            Currency = "USD",
            TotalQuantity = 5,
            IsActive = true
        };

        await using (var db = sql.Context())
        {
            var controller = Equipments(db);

            var result = await controller.Create(equipment);

            Assert.IsType<RedirectToActionResult>(result);
        }

        await using var check = sql.Context();

        var saved = await check.Equipment
            .SingleAsync(e => e.Id == equipment.Id);

        Assert.Equal(1L, saved.Revision);
        Assert.True(saved.IsActive);
        Assert.Equal(5, saved.TotalQuantity);

        var envelope = Assert.Single(
            await GetEquipmentEventsAsync(check, equipment.Id));

        Assert.Equal(saved.Id, envelope.Payload.EquipmentId);
        Assert.Equal(saved.SKU, envelope.Payload.Sku);
        Assert.Equal(saved.Name, envelope.Payload.Name);
        Assert.Equal(saved.CategoryId, envelope.Payload.CategoryId);
        Assert.Equal(saved.DailyPrice, envelope.Payload.DailyPrice);
        Assert.Equal(saved.Currency, envelope.Payload.Currency);
        Assert.Equal(saved.Description, envelope.Payload.Description);
        Assert.Equal(saved.ImageUrl, envelope.Payload.ImageUrl);
        Assert.Equal(1L, envelope.Payload.Revision);
        Assert.True(envelope.Payload.IsActive);
        Assert.Equal(saved.UpdatedAtUtc, envelope.Payload.UpdatedAtUtc);

        var message = await check.OutboxMessages
            .SingleAsync(m => m.MessageId == envelope.MessageId);

        Assert.Equal(RoutingKeys.EquipmentUpserted, message.RoutingKey);
        Assert.Equal(RabbitMqTopology.EventsExchange, message.Exchange);
        Assert.Equal(message.CorrelationId, envelope.CorrelationId);
        Assert.Null(message.PublishedAtUtc);
    }

    [Fact]
    public async Task Edit_equipment_increments_revision_and_queues_event()
    {
        var category = await CreateTestCategoryAsync();

        var equipment = new Equipment
        {
            Id = Guid.NewGuid(),
            SKU = Guid.NewGuid().ToString("N").ToUpperInvariant(),
            Name = "Original Camera",
            CategoryId = category.Id,
            DailyPrice = 30m,
            Currency = "USD",
            TotalQuantity = 5,
            IsActive = true,
            Revision = 1
        };

        await using (var db = sql.Context())
        {
            db.Equipment.Add(equipment);

            await db.SaveChangesAsync();
        }

        equipment.Name = "Updated Camera";
        equipment.DailyPrice = 45m;

        await using (var db = sql.Context())
        {
            var controller = Equipments(db);

            var result = await controller.Edit(
                equipment.Id,
                equipment);

            Assert.IsType<RedirectToActionResult>(result);
        }

        await using var check = sql.Context();

        var saved = await check.Equipment
            .SingleAsync(e => e.Id == equipment.Id);

        Assert.Equal(2L, saved.Revision);
        Assert.Equal("Updated Camera", saved.Name);
        Assert.Equal(45m, saved.DailyPrice);

        var envelope = Assert.Single(
            await GetEquipmentEventsAsync(check, equipment.Id));

        Assert.Equal(2L, envelope.Payload.Revision);
        Assert.Equal("Updated Camera", envelope.Payload.Name);
        Assert.Equal(45m, envelope.Payload.DailyPrice);
        Assert.Equal(saved.UpdatedAtUtc, envelope.Payload.UpdatedAtUtc);
    }

    [Fact]
    public async Task Deactivate_equipment_preserves_record_and_queues_event()
    {
        var category = await CreateTestCategoryAsync();

        var equipment = new Equipment
        {
            Id = Guid.NewGuid(),
            SKU = Guid.NewGuid().ToString("N").ToUpperInvariant(),
            Name = "Test Camera",
            CategoryId = category.Id,
            DailyPrice = 30m,
            Currency = "USD",
            TotalQuantity = 5,
            IsActive = true,
            Revision = 1
        };

        await using (var db = sql.Context())
        {
            db.Equipment.Add(equipment);

            await db.SaveChangesAsync();
        }

        await using (var db = sql.Context())
        {
            var controller = Equipments(db);

            var result = await controller.DeleteConfirmed(
                equipment.Id);

            Assert.IsType<RedirectToActionResult>(result);
        }

        await using var check = sql.Context();

        var saved = await check.Equipment
            .SingleAsync(e => e.Id == equipment.Id);

        Assert.False(saved.IsActive);
        Assert.Equal(2L, saved.Revision);
        Assert.Equal(5, saved.TotalQuantity);

        var envelope = Assert.Single(
            await GetEquipmentEventsAsync(check, equipment.Id));

        Assert.False(envelope.Payload.IsActive);
        Assert.Equal(2L, envelope.Payload.Revision);
    }

    [Fact]
    public async Task Invalid_equipment_does_not_queue_outbox_message()
    {
        var equipment = new Equipment
        {
            SKU = Guid.NewGuid().ToString("N").ToUpperInvariant(),
            Name = "Invalid Camera",
            CategoryId = Guid.NewGuid(),
            DailyPrice = 30m,
            Currency = "USD",
            TotalQuantity = 5,
            IsActive = true
        };

        await using (var db = sql.Context())
        {
            var controller = Equipments(db);

            var result = await controller.Create(equipment);

            Assert.IsType<ViewResult>(result);
            Assert.False(controller.ModelState.IsValid);
        }

        await using var check = sql.Context();

        Assert.False(await check.Equipment
            .AnyAsync(e => e.SKU == equipment.SKU));

        var messages = await check.OutboxMessages
            .Where(m => m.MessageType == MessageTypes.EquipmentUpserted)
            .ToListAsync();

        Assert.DoesNotContain(messages, m =>
            MessagingJson
                .DeserializeEnvelope<EquipmentUpserted>(m.PayloadJson)
                .Payload.Sku == equipment.SKU);
    }
    [Fact]
    public async Task Failed_database_save_does_not_persist_catalogue_event()
    {
        var existingCategory = await CreateTestCategoryAsync();

        var duplicateCategory = new EquipmentCategory
        {
            Id = Guid.NewGuid(),
            Name = existingCategory.Name,
            Description = "Duplicate category",
            IsActive = true,
            Revision = 1,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        await using (var db = sql.Context())
        {
            var catalogueEventService = new CatalogueEventService(db);

            db.EquipmentCategories.Add(duplicateCategory);

            catalogueEventService.QueueCategoryUpserted(
                duplicateCategory);

            await Assert.ThrowsAsync<DbUpdateException>(
                () => db.SaveChangesAsync());
        }

        await using var check = sql.Context();

        Assert.False(await check.EquipmentCategories
            .AnyAsync(c => c.Id == duplicateCategory.Id));

        Assert.True(await check.EquipmentCategories
            .AnyAsync(c => c.Id == existingCategory.Id));

        var messages = await check.OutboxMessages
            .Where(m => m.MessageType == MessageTypes.CategoryUpserted)
            .ToListAsync();

        Assert.DoesNotContain(messages, m =>
            MessagingJson
                .DeserializeEnvelope<CategoryUpserted>(m.PayloadJson)
                .Payload.CategoryId == duplicateCategory.Id);
    }
    [Fact]
    public async Task Repeated_category_deactivation_does_not_queue_duplicate_event()
    {
        var category = await CreateTestCategoryAsync();

        await using (var db = sql.Context())
        {
            var controller = Categories(db);

            var result = await controller.DeleteConfirmed(category.Id);

            Assert.IsType<RedirectToActionResult>(result);
        }

        await using (var db = sql.Context())
        {
            var controller = Categories(db);

            var result = await controller.DeleteConfirmed(category.Id);

            Assert.IsType<RedirectToActionResult>(result);
        }

        await using var check = sql.Context();

        var saved = await check.EquipmentCategories
            .SingleAsync(c => c.Id == category.Id);

        Assert.False(saved.IsActive);
        Assert.Equal(2L, saved.Revision);

        var messages = await check.OutboxMessages
            .Where(m => m.MessageType == MessageTypes.CategoryUpserted)
            .ToListAsync();

        var envelope = MessagingJson.DeserializeEnvelope<CategoryUpserted>(Assert.Single(messages, m =>
            MessagingJson.DeserializeEnvelope<CategoryUpserted>(m.PayloadJson).Payload.CategoryId == category.Id).PayloadJson);

        Assert.False(envelope.Payload.IsActive);
        Assert.Equal(2L, envelope.Payload.Revision);
    }
}
