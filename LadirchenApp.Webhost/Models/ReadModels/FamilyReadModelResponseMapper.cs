using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using LadirchenApp.Application.Aggregates;
using LadirchenApp.Application.Persistence;
using LadirchenApp.Domain.Avatar;
using LadirchenApp.Domain.Economy;
using LadirchenApp.Domain.Family;
using LadirchenApp.Domain.Family.Permissions;
using LadirchenApp.Domain.Family.Setup;
using LadirchenApp.Domain.House.Shop;
using LadirchenApp.Domain.Shared;

namespace LadirchenApp.Webhost.Models.ReadModels;

internal static class FamilyReadModelResponseMapper
{
  public static ContributionsReadModelResponse Map(
    ContributionsFamilyReadModelProjection source
  )
  {
    ArgumentNullException.ThrowIfNull(source);
    var presentations = source.Presentation.Contributions.ToDictionary(
      item => item.ContributionId
    );
    var contributions = source.Economy.Contributions
      .Where(contribution => source.CalculatedState.Contributions.ContainsKey(contribution.Id))
      .Where(contribution => !Required(
        presentations,
        contribution.Id,
        "The contribution presentation is missing."
      ).IsFocus)
      .Where(contribution =>
        source.ViewerRole != MemberRole.Child
        || Required(
          presentations,
          contribution.Id,
          "The contribution presentation is missing."
        ).IsVisibleToChildren
      )
      .Where(contribution =>
        source.ViewerRole != MemberRole.Child
        || (
          contribution.Status != ContributionStatus.Approved
          && (contribution.AssigneeId is null || contribution.AssigneeId == source.ViewerId)
        )
      )
      .Select(contribution =>
    {
      var presentation = Required(
        presentations,
        contribution.Id,
        "The contribution presentation is missing."
      );
      var calculated = Required(
        source.CalculatedState.Contributions,
        contribution.Id,
        "The contribution calculation is missing."
      );
      var kind = FormatContributionKind(contribution.Kind);

      return new ContributionReadModelItem(
        contribution.Id.Value,
        null,
        contribution.Title,
        presentation.Description,
        presentation.Icon,
        presentation.Category,
        string.Empty,
        "contributions.dynamic.familyArea",
        kind,
        FormatContributionStatus(contribution.Status),
        contribution.Reward.Value,
        calculated.ProjectedReward,
        contribution.Energy.Value,
        contribution.AssigneeId?.Value,
        presentation.DueDate?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? string.Empty,
        presentation.DueDate is null
          ? kind == "basic" ? "contributions.dynamic.daily" : "contributions.dynamic.optional"
          : null,
        kind == "basic" ? "sparkle" : null,
        contribution.Rating?.Value,
        Identifiers(contribution.InvitedPartners),
        Identifiers(calculated.PartnerableMemberIds),
        contribution.EarnedReward?.BaseReward,
        contribution.EarnedReward?.RatingBonus,
        contribution.EarnedReward?.Multiplier,
        FormatInstant(contribution.ApprovedAt),
        contribution.Status == ContributionStatus.Approved
          ? presentation.RewardCelebrated
          : null,
        presentation.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        presentation.Recurrence,
        presentation.IsVisibleToChildren
      );
    }).ToArray();
    var visibleContributionIds = contributions
      .Select(contribution => new ContributionId(contribution.Id))
      .ToHashSet();
    var focusGoals = source.Economy.Contributions
      .Where(contribution => presentations.GetValueOrDefault(contribution.Id)?.IsFocus == true)
      .Where(focus => source.ViewerRole != MemberRole.Child || focus.AssigneeId == source.ViewerId)
      .Select(focus =>
      {
        var presentation = Required(presentations, focus.Id, "The focus presentation is missing.");
        var preparations = source.Economy.Contributions
          .Where(item => presentations.GetValueOrDefault(item.Id)?.FocusId == focus.Id.Value)
          .ToArray();
        var completed = preparations.Count(item => item.Status == ContributionStatus.Approved);
        var progress = preparations.Length == 0
          ? 0
          : (int)Math.Round(completed * 100m / preparations.Length, MidpointRounding.AwayFromZero);
        var focusCompleted = presentation.FocusCompleted
          || (preparations.Length > 0 && completed == preparations.Length);
        var assigneeId = focus.AssigneeId
          ?? throw new InvalidOperationException("A focus requires an assignee.");
        var startDate = presentation.FocusStartDate
          ?? throw new InvalidOperationException("A focus requires a start date.");
        var endDate = presentation.FocusEndDate
          ?? throw new InvalidOperationException("A focus requires an end date.");

        return new FocusGoalReadModelItem(
          focus.Id.Value,
          focus.Title,
          presentation.Description,
          presentation.Icon,
          presentation.FocusPeriod ?? "date",
          startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
          endDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
          assigneeId.Value,
          presentation.FocusCompletionBonus,
          presentation.FocusBonusPaid,
          focusCompleted,
          progress,
          100 - progress,
          preparations.Select(item => item.Id.Value).ToArray()
        );
      }).ToArray();
    var persistedAchievementIds = source.Presentation.FocusAchievements
      .Select(item => item.FocusId)
      .ToHashSet();
    var derivedAchievements = source.Economy.Contributions
      .Where(focus => presentations.GetValueOrDefault(focus.Id)?.IsFocus == true)
      .Where(focus => !persistedAchievementIds.Contains(focus.Id))
      .Select(focus =>
      {
        var focusPresentation = Required(presentations, focus.Id, "The focus presentation is missing.");
        var preparations = source.Economy.Contributions
          .Where(item => presentations.GetValueOrDefault(item.Id)?.FocusId == focus.Id.Value)
          .ToArray();
        var completedPreparations = preparations
          .Where(item => item.Status == ContributionStatus.Approved)
          .ToArray();

        if (preparations.Length == 0 || completedPreparations.Length != preparations.Length)
        {
          return null;
        }

        return new FocusAchievementPresentationState(
          focus.Id,
          focus.AssigneeId ?? throw new InvalidOperationException("A focus requires an assignee."),
          focus.Title,
          focusPresentation.Description,
          focusPresentation.Icon,
          focusPresentation.FocusStartDate
            ?? throw new InvalidOperationException("A focus requires a start date."),
          focusPresentation.FocusEndDate
            ?? throw new InvalidOperationException("A focus requires an end date."),
          completedPreparations
            .Select(item => item.ApprovedAt)
            .OfType<DateTimeOffset>()
            .DefaultIfEmpty(new DateTimeOffset(
              (focusPresentation.FocusEndDate
                ?? throw new InvalidOperationException("A focus requires an end date."))
                .ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
            ))
            .Max(),
          completedPreparations.Length,
          completedPreparations.Sum(item => item.EarnedReward?.Total ?? item.Reward.Value),
          completedPreparations.Sum(item => item.Energy.Value)
        );
      })
      .OfType<FocusAchievementPresentationState>();
    var focusAchievements = source.Presentation.FocusAchievements
      .Concat(derivedAchievements)
      .Where(item => source.ViewerRole != MemberRole.Child || item.ChildId == source.ViewerId)
      .OrderByDescending(item => item.AchievedAt)
      .Select(item => new FocusAchievementReadModelItem(
        item.FocusId.Value,
        item.ChildId.Value,
        item.Title,
        item.Description,
        item.Icon,
        item.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        item.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        FormatInstant(item.AchievedAt),
        item.PreparationCount,
        item.EarnedLadirchen,
        item.EarnedEnergy
      ))
      .ToArray();
    var promotions = source.Economy.Promotions
      .Where(promotion => visibleContributionIds.Contains(promotion.ContributionId))
      .Select(promotion =>
      new ContributionPromotionReadModelItem(
        promotion.Id.Value,
        null,
        promotion.ContributionId.Value,
        string.Empty,
        "contributions.promotions.multiplierTitle",
        promotion.Multiplier.Value,
        promotion.Deadline.ToString(),
        promotion.TeamworkBonus.Value,
        promotion.Active,
        Required(
          source.CalculatedState.PromotionAvailability,
          promotion.Id,
          "The promotion calculation is missing."
        )
      )
    ).ToArray();

    return new ContributionsReadModelResponse(
      source.ReadModelType,
      source.Revision,
      new ContributionsReadModelState(
        contributions,
        IntegerMap(source.CalculatedState.CurrentWeekApprovedContributionCountByMember),
        DecimalMap(source.CalculatedState.CurrentWeekEarnedByMember),
        source.CalculatedState.PerfectRatingBonusPercent,
        promotions,
        DecimalMap(source.CalculatedState.TodayEarnedByMember),
        focusGoals,
        focusAchievements,
        DecimalMap(source.CalculatedState.TotalEarnedByMember),
        IntegerMap(source.CalculatedState.TotalApprovedContributionCountByMember)
      )
    );
  }

  public static FamilyProfileReadModelResponse Map(FamilyProfileReadModelProjection source)
  {
    ArgumentNullException.ThrowIfNull(source);
    var members = source.Members.Select(member =>
    {
      source.Permissions.TryGetValue(member.Id, out var permissions);

      return new FamilyMemberReadModel(
        member.Id.Value,
        member.Name,
        member.Nickname,
        member.Avatar ?? (member.Role == MemberRole.Child ? "🧒" : "🧑"),
        member.Color ?? (member.Role == MemberRole.Child ? "#58aa82" : "#7e8db8"),
        FormatMemberRole(member.Role),
        member.Role == MemberRole.Guardian ? FormatGuardianAccess(member.Access) : null,
        member.ParticipatesInWeeklyGoal,
        source.WeeklyStreaks.GetValueOrDefault(member.Id),
        source.EmailVisibleMemberIds.Contains(member.Id) ? member.EmailAddress : null,
        member.InvitationPending,
        MapAvatarAppearance(member.Appearance),
        permissions is null ? null : MapPermissions(permissions)
      );
    }).ToArray();
    var pets = source.Pets.Select(pet => new FamilyPetReadModel(
      pet.Id.Value,
      pet.Name,
      FormatPetKind(pet.Kind),
      pet.Avatar ?? "🐾",
      pet.Color ?? "#7e8db8"
    )).ToArray();

    return new FamilyProfileReadModelResponse(
      source.ReadModelType,
      source.Revision,
      new FamilyProfileReadModelState(
        MapAvatarCatalog(source.AvatarCatalog),
        members,
        source.OnboardingCompleted,
        pets,
        source.SubscriptionTier,
        source.TimeZone.Value
      )
    );
  }

  public static FamilyProgressionReadModelResponse Map(
    FamilyProgressionReadModelProjection source
  )
  {
    ArgumentNullException.ThrowIfNull(source);
    var members = source.MemberProgressions.ToDictionary(
      item => item.Key.Value,
      item => new MemberProgressionReadModel(
        item.Value.ApprovedDates
          .Select(date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
          .ToArray(),
        item.Value.Evaluation.Participation.AverageBasicRating,
        item.Value.Evaluation.Participation.EffectiveCompletionPercent,
        item.Value.EnergyContribution,
        item.Value.Evaluation.Stage.Id,
        item.Value.Evaluation.Stage.Position,
        item.Value.Evaluation.Value.Capped,
        item.Value.SavingsInterestRate.Value,
        item.Value.Evaluation.Participation.StreakDays
      ),
      StringComparer.Ordinal
    );

    return new FamilyProgressionReadModelResponse(
      source.ReadModelType,
      source.Revision,
      new FamilyProgressionReadModelState(
        source.CanCloseWeekSuccessfully,
        source.CompletedWeeklyStreak,
        source.FamilyDailyStreak,
        source.CurrentWeekTarget,
        source.FamilyEnergy,
        source.HouseAtmosphere,
        source.HouseLevel,
        source.HouseVisualLevel,
        source.MaximumSavingsInterestRate.Value,
        source.MinimumSuccessfulWeekEnergy,
        members
      )
    );
  }

  public static HomeCustomizationReadModelResponse Map(
    HomeCustomizationReadModelProjection source
  )
  {
    ArgumentNullException.ThrowIfNull(source);
    var customization = source.Customization;
    var accessories = customization.Accessories.ToDictionary(item => item.Id, StringComparer.Ordinal);
    var themes = customization.Themes.ToDictionary(item => item.Id, StringComparer.Ordinal);
    var roomDesigns = customization.RoomDesigns.ToDictionary(item => item.Id, StringComparer.Ordinal);
    var catalogAccessories = HouseShopCatalog.Accessories.Select(item =>
    {
      var accessory = accessories[item.Key];
      var price = customization.CatalogPrice("accessory", item.Key);

      return new HouseAccessoryCatalogEntryReadModel(
        source.Capabilities.AvailableAccessoryIds.Contains(item.Key),
        HouseShopCatalog.CatalogAreaForAccessory(item.Key),
        item.Key,
        item.Value.MinimumLevel,
        accessory.Owned,
        accessory.Price,
        CapabilityMemberIds(
          source.CapabilityMemberId,
          source.Capabilities.PurchasableAccessoryIds.Contains(item.Key)
        ),
        price.Price,
        accessory.Price != price.Price,
        price.PromotionUntil
      );
    }).ToArray();
    var catalogAreas = HouseShopCatalog.AreaMinimumLevels.Select(item =>
      new HouseAreaCatalogEntryReadModel(
        source.Capabilities.AvailableAreaIds.Contains(item.Key),
        item.Key,
        item.Value
      )
    ).ToArray();
    var catalogFurnitureSets = HouseShopCatalog.FurnitureSets.Select(item =>
    {
      var price = customization.CatalogPrice("furniture-set", item.Key);
      var effectivePrice = price.EffectivePrice(source.CatalogDate);

      return new FurnitureSetCatalogEntryReadModel(
        item.Value.AccessoryIds,
        source.Capabilities.AvailableFurnitureSetIds.Contains(item.Key),
        item.Value.AccessoryIds.Any(id =>
          HouseShopCatalog.CatalogAreaForAccessory(id) == "outside"
        ) ? "outside" : "inside",
        item.Key,
        item.Value.MinimumLevel,
        source.Capabilities.OwnedFurnitureSetIds.Contains(item.Key),
        effectivePrice,
        CapabilityMemberIds(
          source.CapabilityMemberId,
          source.Capabilities.PurchasableFurnitureSetIds.Contains(item.Key)
        ),
        price.Price,
        effectivePrice != price.Price,
        price.PromotionUntil
      );
    }).ToArray();
    var catalogHouseStages = HouseShopCatalog.HouseStages.Select(stage =>
      new HouseStageCatalogEntryReadModel(
        source.HouseLevel == stage.Level,
        stage.Id,
        stage.Level,
        stage.RoomCount
      )
    ).ToArray();
    var catalogRoomDesigns = HouseShopCatalog.RoomDesigns.Select(item =>
    {
      var design = roomDesigns[item.Key];
      var price = customization.CatalogPrice("room-design", item.Key);

      return new RoomDesignCatalogEntryReadModel(
        source.Capabilities.AvailableRoomDesignIds.Contains(item.Key),
        item.Value.Area,
        item.Key,
        item.Value.MinimumLevel,
        design.Owned,
        design.Price,
        CapabilityMemberIds(
          source.CapabilityMemberId,
          source.Capabilities.PurchasableRoomDesignIds.Contains(item.Key)
        ),
        item.Value.ThemeId,
        price.Price,
        design.Price != price.Price,
        price.PromotionUntil
      );
    }).ToArray();
    var catalogThemes = HouseShopCatalog.Themes.Select(item =>
    {
      var price = customization.CatalogPrice("theme", item.Key);
      var theme = themes[item.Key];

      return new HouseThemeCatalogEntryReadModel(
        true,
        item.Key,
        theme.Owned,
        theme.Price,
        CapabilityMemberIds(
          source.CapabilityMemberId,
          source.Capabilities.PurchasableThemeIds.Contains(item.Key)
        ),
        price.Price,
        theme.Price != price.Price,
        price.PromotionUntil
      );
    }).ToArray();
    var state = new HomeCustomizationReadModelState(
      new HomeCapabilitiesReadModel(source.Capabilities.CanArrangeHouse),
      new HomeCatalogReadModel(
        catalogAccessories,
        catalogAreas,
        catalogFurnitureSets,
        catalogHouseStages,
        catalogRoomDesigns,
        catalogThemes
      ),
      customization.Accessories.Select(item =>
        new HouseAccessoryReadModel(item.Id, item.Equipped, item.Owned)
      ).ToArray(),
      customization.Themes.Select(item => new HouseEditionReadModel(item.Id, item.Owned)).ToArray(),
      customization.Placements.Select(item => new HousePlacementReadModel(
        item.Id,
        item.EntityType,
        item.EntityId,
        item.Placement.Area,
        item.Placement.X,
        item.Placement.Y,
        item.Placement.Scale
      )).ToArray(),
      customization.RoomDesigns.Select(item =>
        new RoomDesignReadModel(item.Id, item.Owned)
      ).ToArray(),
      customization.RoomDesigns
        .Where(item => item.Selected)
        .Select(item => new SelectedRoomDesignReadModel(item.Id, item.Room))
        .ToArray(),
      customization.SelectedThemeId
    );

    return new HomeCustomizationReadModelResponse(
      source.ReadModelType,
      source.Revision,
      state
    );
  }

  public static RewardShopReadModelResponse Map(RewardShopReadModelProjection source)
  {
    ArgumentNullException.ThrowIfNull(source);
    var presentations = source.Presentation.ShopRewards.ToDictionary(item => item.RewardId);
    var pendingRequests = source.Economy.RedemptionRequests
      .Where(item => item.Status == RedemptionStatus.Pending)
      .ToDictionary(item => item.RewardId);
    var rewards = source.Economy.ShopRewards
      .Where(reward => source.VisibleRewardIds.Contains(reward.Id))
      .Select(reward =>
      {
        var presentation = Required(
          presentations,
          reward.Id,
          "The reward presentation is missing."
        );
        var availability = Required(
          source.Availability,
          reward.Id,
          "The reward availability is missing."
        );
        pendingRequests.TryGetValue(reward.Id, out var request);

        return new ShopRewardReadModel(
          reward.Id.Value,
          null,
          reward.Title,
          presentation.Description,
          presentation.Icon,
          reward.EffectivePrice(source.LocalDate).Value,
          reward.PromotionIsActive(source.LocalDate) ? reward.Price.Value : null,
          reward.PromotionIsActive(source.LocalDate),
          FormatDate(reward.PromotionUntil),
          FormatRewardCategory(reward.Category),
          reward.DurationMinutes,
          reward.Quantity,
          presentation.Conditions,
          FormatDate(reward.Window.From),
          FormatDate(reward.Window.Until),
          reward.IsVisible,
          FormatRewardStatus(reward.Status),
          request?.RequesterId.Value,
          availability.Published,
          FormatPublicationStatus(availability.PublicationStatus),
          FormatNextPublicationChange(availability.NextPublicationChangeDate, source.TimeZone),
          ViewerCapability(availability.RequestableByMemberIds, source.ViewerId),
          ViewerCapability(availability.CancellableByMemberIds, source.ViewerId),
          ViewerCapability(availability.ApprovableByMemberIds, source.ViewerId)
        );
      }).ToArray();
    var timeRewards = source.Economy.RedemptionRequests
      .Where(request => request.Status == RedemptionStatus.Approved)
      .Where(request => request.DurationMinutes is not null && request.TimerRemainingSeconds is not null)
      .Where(request => request.TimerCancelledAt is null)
      .Where(request => request.RemainingSeconds(source.Now) > 0)
      .Where(request => source.MayManageShop || request.RequesterId == source.ViewerId)
      .Where(request => source.Economy.ShopRewards.Any(reward => reward.Id == request.RewardId))
      .Select(request =>
      {
        var reward = source.Economy.ShopRewards.Single(item => item.Id == request.RewardId);
        var presentation = Required(
          presentations,
          reward.Id,
          "The time reward presentation is missing."
        );
        var remaining = request.RemainingSeconds(source.Now);
        var running = remaining > 0 && request.TimerStartedAt is not null;
        var paused = remaining > 0 && request.TimerStartedAt is null;
        var mayControl = request.RequesterId == source.ViewerId || source.MayAdministerShop;

        return new ShopTimeRewardReadModel(
          request.Id.Value,
          reward.Id.Value,
          request.RequesterId.Value,
          reward.Title,
          presentation.Icon,
          request.DurationMinutes!.Value,
          remaining,
          remaining == 0 ? "expired" : paused ? "paused" : "running",
          FormatInstant(request.TimerStartedAt),
          running ? FormatInstant(source.Now.AddSeconds(remaining)) : null,
          running && mayControl,
          paused && mayControl,
          source.MayAdministerShop,
          source.MayAdministerShop
        );
      })
      .OrderByDescending(timer => timer.Status == "running")
      .ThenBy(timer => timer.ChildId, StringComparer.Ordinal)
      .ToArray();

    return new RewardShopReadModelResponse(
      source.ReadModelType,
      source.Revision,
      new RewardShopReadModelState(
        source.RedemptionOpen,
        Identifiers(source.ShopTaskGateOverrideMemberIds.OrderBy(item => item.Value, StringComparer.Ordinal)),
        rewards,
        timeRewards
      )
    );
  }

  public static SavingsReadModelResponse Map(SavingsFamilyReadModelProjection source)
  {
    ArgumentNullException.ThrowIfNull(source);
    var accountStatement = MapAccountStatement(source);
    var goalPresentations = source.Presentation.SavingGoals.ToDictionary(item => item.GoalId);
    var giftPresentations = source.Presentation.GuardianGifts.ToDictionary(item => item.GiftId);
    var goals = source.Economy.SavingsGoals
      .Where(goal => source.CalculatedState.Goals.ContainsKey(goal.Id))
      .Select(goal =>
      {
        var presentation = Required(
          goalPresentations,
          goal.Id,
          "The savings-goal presentation is missing."
        );
        var calculated = source.CalculatedState.Goals[goal.Id];
        var cancellationRequest = calculated.CancellationRequest is null
          ? null
          : new SavingGoalCancellationRequestReadModel(
            calculated.CancellationRequest.RequestedByMemberId.Value,
            Identifiers(calculated.CancellationRequest.ConsentedMemberIds),
            Identifiers(calculated.CancellationRequest.PendingMemberIds)
          );
        var commandLimits = calculated.CommandLimits.ToDictionary(
          item => item.Key.Value,
          item => new SavingsGoalCommandLimitsReadModel(
            item.Value.CanApproveCancellation,
            item.Value.CanCancel,
            item.Value.CanDissolve,
            item.Value.CanRejectCancellation,
            item.Value.CanRequestCancellation,
            item.Value.CanWithdraw,
            item.Value.MaximumDepositAmount,
            item.Value.MaximumSupportAmount
          ),
          StringComparer.Ordinal
        );

        return new SavingGoalReadModel(
          goal.Id.Value,
          null,
          goal.Title,
          presentation.Icon,
          goal.Owner.IsFamily ? "family" : goal.Owner.MemberId!.Value,
          goal.Target,
          goal.Saved,
          goal.StarterBonus,
          FormatInstant(goal.CreatedAt),
          goal.InterestEarned,
          calculated.ProjectedInterestCredit,
          calculated.RemainingAmount,
          calculated.WithdrawableBalance,
          Identifiers(calculated.VisibleToMemberIds),
          Identifiers(goal.Participants),
          source.Economy.SavingsVouchers.Any(item => item.Id == goal.Id)
            ? goal.Id.Value
            : null,
          cancellationRequest,
          commandLimits,
          FormatGoalVisibility(goal.Visibility),
          goal.Owner.IsFamily,
          goal.Cheered
        );
      }).ToArray();
    var vouchers = source.Economy.SavingsVouchers
      .Where(voucher => source.CalculatedState.Vouchers.ContainsKey(voucher.Id))
      .Select(voucher =>
      {
        var calculated = source.CalculatedState.Vouchers[voucher.Id];

        return new SavingsVoucherReadModel(
          voucher.Id.Value,
          voucher.Id.Value,
          voucher.Amount,
          voucher.OwnerId?.Value,
          Identifiers(voucher.Participants),
          Identifiers(voucher.Consents),
          VoucherStatus(voucher),
          FormatInstant(voucher.RedeemedAt),
          Identifiers(calculated.VisibleToMemberIds),
          Identifiers(calculated.ConsentableByMemberIds),
          Identifiers(calculated.RedeemableByMemberIds)
        );
      }).ToArray();
    var gifts = source.Economy.GuardianGoalGifts
      .Where(gift => gift.Id is not null)
      .Where(gift => source.CalculatedState.VisibleBalanceMemberIds.Contains(gift.OwnerId))
      .Select(gift =>
      {
        var presentation = Required(
          giftPresentations,
          gift.Id!,
          "The guardian-gift presentation is missing."
        );

        return new GuardianGiftReadModel(
          gift.Id!.Value,
          gift.OwnerId.Value,
          presentation.SenderName,
          presentation.GoalTitle,
          gift.Destination == GiftDestination.Goal ? "goal" : "balance",
          gift.Amount
        );
      }).ToArray();

    return new SavingsReadModelResponse(
      source.ReadModelType,
      source.Revision,
      new SavingsReadModelState(
        accountStatement,
        Identifiers(source.CalculatedState.VisibleStatementMemberIds.OrderBy(item => item.Value, StringComparer.Ordinal)),
        DecimalMap(source.CalculatedState.AvailableBalances),
        DecimalMap(source.CalculatedState.Balances),
        source.CalculatedState.BehaviorStatuses.ToDictionary(
          item => item.Key.Value,
          item => new ChildBehaviorStatusReadModel(
            item.Key.Value,
            item.Value.Level.ToString().ToLowerInvariant(),
            item.Value.WarningCount,
            item.Value.TasksBlocked,
            item.Value.LastReason,
            FormatInstant(item.Value.UpdatedAtUtc)
          ),
          StringComparer.Ordinal
        ),
        source.Currency.ToString(),
        goals,
        source.ExchangeRate.LadirchenPerCurrencyUnit,
        gifts,
        source.CalculatedState.PendingBehaviorNotices.Select(item => new BehaviorNoticeReadModel(
          item.Id.Value,
          item.ChildId.Value,
          item.GuardianId.Value,
          item.Level.ToString().ToLowerInvariant(),
          item.DeductedAmount,
          item.Reason,
          FormatInstant(item.OccurredAtUtc)!
        )).ToArray(),
        source.Economy.SettledInterestPeriods
          .OrderBy(item => item.Start)
          .Select(item => item.Key)
          .ToArray(),
        DecimalMap(source.CalculatedState.SharedSavedBalances),
        vouchers
      )
    );
  }

  private static IReadOnlyList<AccountStatementReadModelItem> MapAccountStatement(
    SavingsFamilyReadModelProjection source
  )
  {
    var visibleMemberIds = source.CalculatedState.VisibleStatementMemberIds;
    var walletBalances = source.Economy.Wallets.ToDictionary(wallet => wallet.Id, wallet => wallet.Balance);
    var groupsByMember = source.Economy.Ledger
      .Where(entry => visibleMemberIds.Contains(entry.MemberId))
      .GroupBy(entry => entry.MemberId)
      .ToDictionary(group => group.Key, group => group
        .GroupBy(entry => entry.OperationId)
        .Select(operation => operation.OrderBy(entry => entry.EntryId).ToArray())
        .OrderBy(operation => operation[0].OccurredAtUtc)
        .ThenBy(operation => operation[0].EntryId)
        .ToArray());
    var result = new List<AccountStatementReadModelItem>();

    foreach (var memberId in visibleMemberIds.OrderBy(item => item.Value, StringComparer.Ordinal))
    {
      var operations = groupsByMember.GetValueOrDefault(memberId, []);
      var walletDelta = operations.Sum(BalanceChange);
      var runningBalance = walletBalances.GetValueOrDefault(memberId) - walletDelta;

      foreach (var operation in operations)
      {
        var balanceChange = BalanceChange(operation);
        var goalChange = GoalChange(operation);
        var amount = balanceChange != 0
          ? Math.Abs(balanceChange)
          : goalChange != 0
            ? Math.Abs(goalChange)
            : operation.Max(entry => entry.Amount);
        runningBalance += balanceChange;
        var representative = operation[0];
        result.Add(new AccountStatementReadModelItem(
          representative.EntryId.ToString("N", CultureInfo.InvariantCulture),
          memberId.Value,
          FormatInstant(representative.OccurredAtUtc)!,
          amount,
          balanceChange,
          runningBalance,
          Direction(balanceChange, goalChange),
          TransactionType(operation),
          SourceTitle(source.Economy, operation),
          CounterpartyMemberId(operation)?.Value
        ));
      }
    }

    return result
      .OrderByDescending(item => item.OccurredAtUtc, StringComparer.Ordinal)
      .ThenByDescending(item => item.Id, StringComparer.Ordinal)
      .ToArray();
  }

  private static decimal BalanceChange(IReadOnlyList<LedgerEntry> entries)
  {
    return entries.Sum(entry => entry.Kind switch
    {
      LedgerKind.Credit => entry.Amount,
      LedgerKind.Debit or LedgerKind.Capture or LedgerKind.BehaviorWarning => -entry.Amount,
      _ => 0,
    });
  }

  private static decimal GoalChange(IReadOnlyList<LedgerEntry> entries)
  {
    return entries.Sum(entry => entry.Kind switch
    {
      LedgerKind.GoalCredit => entry.Amount,
      LedgerKind.GoalDebit or LedgerKind.BonusForfeited => -entry.Amount,
      _ => 0,
    });
  }

  private static string Direction(decimal balanceChange, decimal goalChange)
  {
    if (balanceChange > 0)
    {
      return "credit";
    }

    if (balanceChange < 0)
    {
      return "debit";
    }

    if (goalChange > 0)
    {
      return "goal-credit";
    }

    if (goalChange < 0)
    {
      return "goal-debit";
    }

    return "neutral";
  }

  private static string TransactionType(IReadOnlyList<LedgerEntry> entries)
  {
    var reasons = entries.Select(entry => entry.Reason).ToHashSet(StringComparer.Ordinal);

    if (reasons.Contains("Contribution reward"))
    {
      return "task-reward";
    }

    if (reasons.Any(reason => reason.StartsWith("Weekly interest ", StringComparison.Ordinal)))
    {
      return "interest";
    }

    return reasons.FirstOrDefault() switch
    {
      "Saving deposit" => "saving-deposit",
      "Saving withdrawal" => "saving-withdrawal",
      "Goal starter bonus" => "goal-starter-bonus",
      "Guardian support" => "guardian-support",
      "Gift to goal" => "gift-to-goal",
      "Gift to family member" or "Gift from family member" => "member-gift",
      "Goal cancellation" or "Goal cancellation refund" or "Non-refundable goal credits forfeited"
        => "goal-cancellation",
      "Savings voucher redeemed" => "voucher-redemption",
      "Savings voucher converted" or "Savings voucher converted to Ladirchen"
        or "Non-refundable voucher credits forfeited" => "voucher-conversion",
      "Shop reservation" => "shop-reservation",
      "Shop reservation released" => "shop-release",
      "Shop redemption" => "shop-purchase",
      "Cancelled time reward refund" => "shop-refund",
      "House content purchase" => "house-purchase",
      "Behavior warning deduction" => "behavior-warning",
      "Behavior status reset" => "behavior-reset",
      "Behavior notice acknowledged" => "behavior-acknowledgement",
      _ when entries.Any(entry => entry.InitiatorId is not null && entry.InitiatorId != entry.MemberId)
        => "manual-adjustment",
      _ => "adjustment",
    };
  }

  private static FamilyMemberId? CounterpartyMemberId(IReadOnlyList<LedgerEntry> entries)
  {
    var representative = entries[0];

    if (representative.Reason == "Gift to family member"
      || representative.Reason == "Gift from family member")
    {
      return representative.SourceId as FamilyMemberId;
    }

    return entries
      .Select(entry => entry.InitiatorId)
      .FirstOrDefault(memberId => memberId is not null && memberId != representative.MemberId);
  }

  private static string? SourceTitle(FamilyEconomy economy, IReadOnlyList<LedgerEntry> entries)
  {
    var storedTitle = entries
      .Select(entry => entry.SourceTitle)
      .FirstOrDefault(title => !string.IsNullOrWhiteSpace(title));

    if (storedTitle is not null)
    {
      return storedTitle;
    }

    foreach (var entry in entries)
    {
      if (entry.SourceId is ContributionId contributionId)
      {
        return economy.Contributions.FirstOrDefault(item => item.Id == contributionId)?.Title;
      }

      if (entry.SourceId is SavingGoalId savingGoalId)
      {
        return economy.SavingsGoals.FirstOrDefault(item => item.Id == savingGoalId)?.Title;
      }

      if (entry.SourceId is RedemptionRequestId requestId)
      {
        var rewardId = economy.RedemptionRequests.FirstOrDefault(item => item.Id == requestId)?.RewardId;

        return rewardId is null
          ? null
          : economy.ShopRewards.FirstOrDefault(item => item.Id == rewardId)?.Title;
      }
    }

    return null;
  }

  private static T Required<TKey, T>(
    IReadOnlyDictionary<TKey, T> values,
    TKey key,
    string message
  )
    where TKey : notnull
  {
    return values.TryGetValue(key, out var value)
      ? value
      : throw new InvalidOperationException(message);
  }

  private static IReadOnlyDictionary<string, decimal> DecimalMap(
    IReadOnlyDictionary<FamilyMemberId, decimal> values
  )
  {
    return values.ToDictionary(item => item.Key.Value, item => item.Value, StringComparer.Ordinal);
  }

  private static IReadOnlyDictionary<string, int> IntegerMap(
    IReadOnlyDictionary<FamilyMemberId, int> values
  )
  {
    return values.ToDictionary(item => item.Key.Value, item => item.Value, StringComparer.Ordinal);
  }

  private static IReadOnlyList<string> Identifiers(IEnumerable<DomainIdentifier> identifiers)
  {
    return identifiers.Select(identifier => identifier.Value).ToArray();
  }

  private static IReadOnlyList<string> CapabilityMemberIds(
    FamilyMemberId memberId,
    bool capable
  )
  {
    return capable ? [memberId.Value] : [];
  }

  private static IReadOnlyList<string> ViewerCapability(
    IReadOnlyCollection<FamilyMemberId> memberIds,
    FamilyMemberId viewerId
  )
  {
    return memberIds.Contains(viewerId) ? [viewerId.Value] : [];
  }

  private static AvatarCatalogReadModel MapAvatarCatalog(AvatarCatalog catalog)
  {
    return new AvatarCatalogReadModel(
      MapAvatarProfileCatalog(catalog, AvatarProfile.Child),
      MapAvatarProfileCatalog(catalog, AvatarProfile.Guardian)
    );
  }

  private static AvatarProfileCatalogReadModel MapAvatarProfileCatalog(
    AvatarCatalog catalog,
    AvatarProfile profile
  )
  {
    return new AvatarProfileCatalogReadModel(
      catalog.Options("accessory", profile),
      catalog.Options("age", profile),
      catalog.Options("face", profile),
      catalog.Options("face shape", profile),
      catalog.Options("fun accessory", profile),
      catalog.Options("hair color", profile),
      catalog.Options("hair", profile),
      catalog.Options("outfit color", profile),
      catalog.Options("outfit", profile),
      catalog.Options("seasonal accessory", profile),
      catalog.Options("skin tone", profile)
    );
  }

  private static AvatarAppearanceReadModel? MapAvatarAppearance(AvatarAppearance? appearance)
  {
    return appearance is null
      ? null
      : new AvatarAppearanceReadModel(
        appearance.Age,
        appearance.SkinTone,
        appearance.FaceShape,
        appearance.Face,
        appearance.Hair,
        appearance.HairColor,
        appearance.Outfit,
        appearance.OutfitColor,
        appearance.Accessory,
        appearance.FunAccessory,
        appearance.SeasonalAccessory
      );
  }

  private static FamilyPermissionsReadModel MapPermissions(FamilyPermissions permissions)
  {
    return new FamilyPermissionsReadModel(
      permissions.InviteMembers,
      permissions.ManageContent,
      permissions.ManageFamily,
      permissions.ManageGoals,
      permissions.SupportGoals,
      permissions.ViewFamilyGoals,
      permissions.ViewGuardianGoals,
      permissions.ManageChildTasks,
      permissions.ReviewChildTasks,
      permissions.ViewTaskAssignments,
      permissions.ViewHouse,
      permissions.PurchaseHouseContentWithoutBalance,
      permissions.ManageShop,
      permissions.ReceivePushNotifications
    );
  }

  private static string FormatContributionKind(ContributionKind kind)
  {
    return kind switch
    {
      ContributionKind.Basic => "basic",
      ContributionKind.Extra => "extra",
      ContributionKind.School => "school",
      _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
  }

  private static string FormatContributionStatus(ContributionStatus status)
  {
    return status switch
    {
      ContributionStatus.Available => "available",
      ContributionStatus.Pending => "pending",
      ContributionStatus.Approved => "approved",
      _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
  }

  private static string FormatMemberRole(MemberRole role)
  {
    return role switch
    {
      MemberRole.Child => "child",
      MemberRole.Guardian => "guardian",
      _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };
  }

  private static string FormatGuardianAccess(GuardianAccess access)
  {
    return access switch
    {
      GuardianAccess.Admin => "admin",
      GuardianAccess.Supporter => "supporter",
      GuardianAccess.External => "external",
      _ => throw new ArgumentOutOfRangeException(nameof(access)),
    };
  }

  private static string FormatPetKind(FamilyPetKind kind)
  {
    return kind switch
    {
      FamilyPetKind.Cat => "cat",
      FamilyPetKind.Dog => "dog",
      FamilyPetKind.Rabbit => "rabbit",
      FamilyPetKind.Bird => "bird",
      FamilyPetKind.Other => "other",
      _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
  }

  private static string FormatRewardCategory(ShopRewardCategory category)
  {
    return category switch
    {
      ShopRewardCategory.Time => "time",
      ShopRewardCategory.Activity => "activity",
      ShopRewardCategory.Allowance => "allowance",
      ShopRewardCategory.Gift => "gift",
      ShopRewardCategory.Privilege => "privilege",
      ShopRewardCategory.Custom => "custom",
      _ => throw new ArgumentOutOfRangeException(nameof(category)),
    };
  }

  private static string FormatRewardStatus(ShopRewardStatus status)
  {
    return status switch
    {
      ShopRewardStatus.Available => "available",
      ShopRewardStatus.Requested => "requested",
      ShopRewardStatus.Redeemed => "redeemed",
      _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
  }

  private static string FormatPublicationStatus(ShopRewardPublicationStatus status)
  {
    return status switch
    {
      ShopRewardPublicationStatus.Hidden => "hidden",
      ShopRewardPublicationStatus.Scheduled => "scheduled",
      ShopRewardPublicationStatus.Expired => "expired",
      ShopRewardPublicationStatus.Visible => "visible",
      _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
  }

  private static string FormatGoalVisibility(GoalVisibility visibility)
  {
    return visibility switch
    {
      GoalVisibility.Family => "family",
      GoalVisibility.Guardians => "guardians",
      GoalVisibility.Private => "private",
      _ => throw new ArgumentOutOfRangeException(nameof(visibility)),
    };
  }

  private static string VoucherStatus(GoalSavingsVoucher voucher)
  {
    if (voucher.RedemptionCount > 0)
    {
      return "redeemed";
    }

    return voucher.Redeemable ? "redeemable" : "pending";
  }

  private static string? FormatInstant(DateTimeOffset? value)
  {
    return value?.ToString("O", CultureInfo.InvariantCulture);
  }

  private static string FormatInstant(DateTimeOffset value)
  {
    return value.ToString("O", CultureInfo.InvariantCulture);
  }

  private static string? FormatDate(DateOnly? value)
  {
    return value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
  }

  private static string? FormatNextPublicationChange(
    DateOnly? transitionDate,
    IanaTimeZone timeZone
  )
  {
    if (transitionDate is null)
    {
      return null;
    }

    var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone.Value);
    var localTransition = DateTime.SpecifyKind(
      transitionDate.Value.ToDateTime(TimeOnly.MinValue),
      DateTimeKind.Unspecified
    );
    var utcTransition = TimeZoneInfo.ConvertTimeToUtc(localTransition, zone);

    return new DateTimeOffset(utcTransition, TimeSpan.Zero).ToString(
      "O",
      CultureInfo.InvariantCulture
    );
  }
}
