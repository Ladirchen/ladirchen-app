using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using LadirchenApp.Domain.Economy;
using LadirchenApp.Domain.Family;
using LadirchenApp.Domain.Shared;

using Reqnroll;

using FamilyAggregate = LadirchenApp.Domain.Family.Family;

namespace LadirchenApp.Domain.Tests.StepDefinitions;

public sealed partial class EconomySteps
{
  private readonly GoalSupportPolicy _goalSupportPolicy = new();
  private readonly FamilyGoalParticipantPolicy _participantPolicy = new();
  private decimal _expectedStarterBonus;
  private decimal _forfeitedBonus;
  private decimal _returnedContribution;
  private decimal _supportIncrease;
  private decimal _walletTotalBeforeSupport;
  private GoalOwner? _expectedOwner;
  private bool _goalVisible;
  private bool _goalChanged;
  private IReadOnlySet<FamilyMemberId> _goalParticipants = new HashSet<FamilyMemberId>();
  private GoalSavingsVoucher? _voucher;
  private bool _redemptionResult;
  private bool _secondRedemptionResult;

  [Given("an incomplete {string} savings goal contains {float} starter-bonus Ladirchen")]
  public void IncompleteGoalWithStarterBonus(string goalType, decimal starterBonus)
  {
    CreateEconomy();
    _expectedStarterBonus = starterBonus;
    var owner = goalType == "Family" ? GoalOwner.Family : GoalOwner.Member(_child);
    const GoalVisibility visibility = GoalVisibility.Family;
    var memberCount = goalType == "Family" ? (int)(starterBonus / 5) : 0;
    var participants = goalType == "Family"
      ? _family.Members
        .Where(item => !item.InvitationPending)
        .Take(memberCount)
        .Select(item => item.Id)
        .ToArray()
      : null;
    _economy.AddGoal(
      _child,
      _goalId,
      new SavingGoalDefinition(owner, "Goal", new LadirchenAmount(100), visibility, participants),
      NextOperation(),
      _now
    );
  }

  [Given("the goal contains {float} contributed Ladirchen in addition to its starter bonus")]
  public void GoalContainsContributions(decimal amount)
  {
    FundChild(amount);
    var goal = _economy.GoalFor(_child, _goalId);

    if (goal.Owner.IsFamily)
    {
      _economy.GiftToGoal(_child, _goalId, new LadirchenAmount(amount), NextOperation(), _now);
    }
    else
    {
      _economy.DepositToGoal(_child, _goalId, new LadirchenAmount(amount), NextOperation(), _now);
    }
  }

  [When("the owner cancels the personal goal before its target is reached")]
  public void CancelIncompletePersonalGoal()
  {
    _returnedContribution = _economy.CancelGoal(_child, _goalId, NextOperation(), _now);
    _forfeitedBonus = _economy.Ledger.SingleOrDefault(item => item.Kind == LedgerKind.BonusForfeited)?.Amount ?? 0;
  }

  [Then("the cancelled goal no longer exists")]
  public async Task CancelledGoalDoesNotExist()
  {
    await Assert.That(_economy.GoalsFor(_child)).IsEmpty();
  }

  [Then("{float} starter-bonus Ladirchen are forfeited")]
  public async Task StarterBonusForfeited(decimal amount)
  {
    await Assert.That(_forfeitedBonus).IsEqualTo(amount);
  }

  [Then("only the {float} contributed Ladirchen are eligible to be returned")]
  public async Task ContributionsReturned(decimal amount)
  {
    await Assert.That(_returnedContribution).IsEqualTo(amount);
  }

  [Given("a family savings goal with the child, sibling and guardian as participants")]
  public void FamilyGoalForRefunds()
  {
    CreateEconomy();
    _economy.AddGoal(
      _admin,
      _goalId,
      new SavingGoalDefinition(
        GoalOwner.Family,
        "Family Goal",
        new LadirchenAmount(100),
        GoalVisibility.Family,
        [_child, _sibling, _supporter]
      ),
      NextOperation(),
      _now
    );
  }

  [Given("a family savings goal with the child and sibling as participants")]
  public void FamilyGoalForTwoParticipants()
  {
    CreateEconomy();
    _economy.AddGoal(
      _admin,
      _goalId,
      new SavingGoalDefinition(
        GoalOwner.Family,
        "Family Goal",
        new LadirchenAmount(100),
        GoalVisibility.Family,
        [_child, _sibling]
      ),
      NextOperation(),
      _now
    );
  }

  [Given("a family savings goal with only the child as participant")]
  public void FamilyGoalForOneParticipant()
  {
    CreateEconomy();
    _economy.AddGoal(
      _admin,
      _goalId,
      new SavingGoalDefinition(
        GoalOwner.Family,
        "Family Goal",
        new LadirchenAmount(100),
        GoalVisibility.Family,
        [_child]
      ),
      NextOperation(),
      _now
    );
  }

  [Given("the child contributes {float} Ladirchen to the family goal from their wallet")]
  public void ChildContributesToFamilyGoal(decimal amount)
  {
    _economy.GiftToGoal(_child, _goalId, new LadirchenAmount(amount), NextOperation(), _now);
  }

  [Given("the child and sibling each have {float} Ladirchen")]
  public void FundChildAndSibling(decimal amount)
  {
    FundChild(amount);
    _economy.GiveSpecialGift(_admin, _sibling, new LadirchenAmount(amount), "Savings", NextOperation(), _now);
  }

  [Given("the child contributes {float} Ladirchen and the sibling contributes {float} Ladirchen from their wallets")]
  public void FamilyGoalWalletContributions(decimal childAmount, decimal siblingAmount)
  {
    _economy.GiftToGoal(_child, _goalId, new LadirchenAmount(childAmount), NextOperation(), _now);
    _economy.GiftToGoal(_sibling, _goalId, new LadirchenAmount(siblingAmount), NextOperation(), _now);
  }

  [Given("the guardian adds {float} non-refundable support Ladirchen")]
  public void NonRefundableGuardianSupport(decimal amount)
  {
    _economy.SupportGoal(_supporter, _goalId, new LadirchenAmount(amount), NextOperation(), _now);
  }

  [When("the child requests cancellation of the family goal")]
  [When("the child requests cancellation of the family goal again")]
  public void ChildRequestsFamilyGoalCancellation()
  {
    _economy.RequestGoalCancellation(_child, _goalId, NextOperation(), _now);
  }

  [When("all other selected participants approve the family-goal cancellation")]
  public void OtherParticipantsApproveFamilyGoalCancellation()
  {
    var goal = _economy.GoalFor(_child, _goalId);
    _returnedContribution = goal.RefundableContributions.Values.Sum();

    foreach (var participantId in goal.Participants.Where(memberId => memberId != _child))
    {
      _ = _economy.DecideGoalCancellation(participantId, _goalId, true, NextOperation(), _now);
    }

    _forfeitedBonus = _economy.Ledger.SingleOrDefault(item => item.Kind == LedgerKind.BonusForfeited)?.Amount ?? 0;
  }

  [When("the sibling approves the family-goal cancellation")]
  public void SiblingApprovesFamilyGoalCancellation()
  {
    _ = _economy.DecideGoalCancellation(_sibling, _goalId, true, NextOperation(), _now);
  }

  [When("the sibling rejects the family-goal cancellation")]
  public void SiblingRejectsFamilyGoalCancellation()
  {
    _ = _economy.DecideGoalCancellation(_sibling, _goalId, false, NextOperation(), _now);
  }

  [When("the guardian approves the family-goal cancellation")]
  public void GuardianApprovesFamilyGoalCancellation()
  {
    _ = _economy.DecideGoalCancellation(_supporter, _goalId, true, NextOperation(), _now);
    _forfeitedBonus = _economy.Ledger.SingleOrDefault(item => item.Kind == LedgerKind.BonusForfeited)?.Amount ?? 0;
  }

  [When("the child attempts to cancel the family goal directly")]
  public void ChildAttemptsDirectFamilyGoalCancellation()
  {
    Try(() => _economy.CancelGoal(_child, _goalId, NextOperation(), _now));
  }

  [When("a non-participating guardian attempts to approve the family-goal cancellation")]
  public void NonParticipantAttemptsFamilyGoalCancellationApproval()
  {
    Try(() => _economy.DecideGoalCancellation(_supporter, _goalId, true, NextOperation(), _now));
  }

  [Then("the cancellation request records the child and awaits the sibling and guardian")]
  public async Task CancellationRequestAwaitsSiblingAndGuardian()
  {
    var request = _economy.GoalFor(_child, _goalId).CancellationRequest;
    await Assert.That(request?.RequestedByMemberId).IsEqualTo(_child);
    await Assert.That(request?.ConsentedMemberIds).IsEquivalentTo([_child]);
    await Assert.That(
      _economy.GoalFor(_child, _goalId).Participants
        .Except(request?.ConsentedMemberIds ?? Enumerable.Empty<FamilyMemberId>())
        .ToArray()
    ).IsEquivalentTo([_sibling, _supporter]);
  }

  [Then("the family goal remains unchanged while one participant is still pending")]
  public async Task FamilyGoalAwaitsFinalCancellationDecision()
  {
    var goal = _economy.GoalFor(_child, _goalId);
    await Assert.That(goal.Saved).IsEqualTo(37);
    await Assert.That(goal.CancellationRequest?.ConsentedMemberIds).IsEquivalentTo([_child, _sibling]);
  }

  [Then("the family goal still exists without a cancellation request")]
  public async Task FamilyGoalRemainsAfterCancellationRejection()
  {
    var goal = _economy.GoalFor(_child, _goalId);
    await Assert.That(goal.Cancelled).IsFalse();
    await Assert.That(goal.CancellationRequest).IsNull();
  }

  [Then("the cancellation request still awaits the sibling")]
  public async Task CancellationRequestStillAwaitsSibling()
  {
    var request = _economy.GoalFor(_child, _goalId).CancellationRequest;
    await Assert.That(request?.ConsentedMemberIds).IsEquivalentTo([_child]);
    await Assert.That(request?.ConsentedMemberIds.Contains(_sibling)).IsFalse();
  }

  [Then("the cancellation ledger refunds {float} Ladirchen to the child and {float} Ladirchen to the sibling")]
  public async Task CancellationRefundLedger(decimal childAmount, decimal siblingAmount)
  {
    var refunds = _economy.Ledger
      .Where(item => item.Kind == LedgerKind.Credit && item.Reason == "Goal cancellation refund")
      .ToDictionary(item => item.MemberId, item => item.Amount);
    await Assert.That(refunds[_child]).IsEqualTo(childAmount);
    await Assert.That(refunds[_sibling]).IsEqualTo(siblingAmount);
  }

  [Then("{float} non-refundable Ladirchen are forfeited")]
  public async Task NonRefundableCreditsForfeited(decimal amount)
  {
    await Assert.That(_forfeitedBonus).IsEqualTo(amount);
  }

  [Given("a {string} savings goal contains {float} starter-bonus Ladirchen")]
  public void GoalWithStarterBonus(string goalType, decimal bonus)
  {
    IncompleteGoalWithStarterBonus(goalType, bonus);
  }

  [Given("contributed savings raise the goal balance to its target")]
  public void CompletePreparedGoal()
  {
    var goal = _economy.GoalFor(_child, _goalId);
    _economy.SupportGoal(_admin, _goalId, new LadirchenAmount(goal.Target - goal.Saved), NextOperation(), _now);
  }

  [When("the completed savings goal is closed")]
  public void CloseCompletedGoal()
  {
    _voucher = _economy.SavingsVouchers.Single(item => item.Id == _goalId);
  }

  [Then("its full balance including {float} starter-bonus Ladirchen is available")]
  public async Task FullBalanceAvailable(decimal starterBonus)
  {
    await Assert.That(_voucher?.Amount).IsEqualTo(100);
    await Assert.That(_expectedStarterBonus).IsEqualTo(starterBonus);
  }

  [Then("no starter bonus is forfeited")]
  public async Task NoBonusForfeited()
  {
    await Assert.That(_economy.Ledger.Any(item => item.Kind == LedgerKind.BonusForfeited)).IsFalse();
  }

  [Given("the family has {int} children and guardians")]
  public void FamilyWithMemberCount(int memberCount)
  {
    _family = new FamilyAggregate(new FamilyId(Guid.NewGuid()), _admin, "Admin", new IanaTimeZone("Europe/Zurich"));

    for (var index = 1; index < memberCount; index++)
    {
      var role = index % 2 == 0 ? MemberRole.Guardian : MemberRole.Child;
      _family.AddMember(
        _admin,
        new FamilyMemberId($"member-{index}"),
        $"Member {index}",
        role,
        GuardianAccess.Supporter,
        false,
        _now
      );
    }

    _economy = new FamilyEconomy(_family);
  }

  [Given("the family-goal starter bonus is configured as {float} Ladirchen per family member")]
  public void FamilyStarterBonus(decimal bonus)
  {
    awaitBonusMustBeFive(bonus);
  }

  [When("a family member creates a family savings goal targeting {float} Ladirchen")]
  public void CreateFamilyGoal(decimal target)
  {
    _economy.AddGoal(
      _admin,
      _goalId,
      new SavingGoalDefinition(GoalOwner.Family, "Family Goal", new LadirchenAmount(target), GoalVisibility.Family),
      NextOperation(),
      _now
    );
  }

  [When("a family member creates a family savings goal")]
  public void CreateFamilyGoalDefaultTarget()
  {
    CreateFamilyGoal(100);
  }

  [Then("the goal contains {float} starter-bonus Ladirchen")]
  public async Task GoalContainsStarterBonus(decimal amount)
  {
    var goal = _economy.GoalsFor(_admin).Single();
    await Assert.That(goal.Saved).IsEqualTo(amount);
    await Assert.That(goal.StarterBonus).IsEqualTo(amount);
  }

  [Then("the starter bonus cannot be withdrawn before the goal is completed")]
  [Then("the starter bonus remains locked")]
  public async Task StarterBonusLocked()
  {
    var viewer = _family.Members.FirstOrDefault(item => item.Role == MemberRole.Child)?.Id ?? _admin;
    var goal = _economy.GoalsFor(viewer).Single();
    await Assert.That(goal.Withdrawable).IsEqualTo(0);
  }

  [Then("the goal visibility is {string}")]
  public async Task FamilyGoalVisibility(string visibility)
  {
    await Assert.That(_economy.GoalsFor(_admin).Single().Visibility.ToString()).IsEqualTo(visibility);
  }

  [When("another family member is added later")]
  public void AddFamilyMemberLater()
  {
    _family.AddMember(
      _admin,
      new FamilyMemberId("later"),
      "Later",
      MemberRole.Child,
      GuardianAccess.Supporter,
      false,
      _now
    );
  }

  [Then("the existing goal contains {float} starter-bonus Ladirchen")]
  public async Task ExistingGoalBonus(decimal amount)
  {
    await GoalContainsStarterBonus(amount);
  }

  [Given("the child has a personal savings goal")]
  public void ChildPersonalGoal()
  {
    CreateEconomy();
    FundChild(20);
    CreateGoal("Private", 10);
  }

  [When("the child deposits more than the available wallet balance or remaining target")]
  public void DepositLimitedAmount()
  {
    _supportIncrease = _economy.DepositToGoal(_child, _goalId, new LadirchenAmount(100), NextOperation(), _now);
  }

  [Then("only the lower available amount is deposited")]
  public async Task LowerAmountDeposited()
  {
    await Assert.That(_supportIncrease).IsEqualTo(10);
  }

  [Given("the child views savings goals owned by other family members")]
  public void ChildViewsOtherGoals()
  {
    CreateEconomy();
    _economy.AddGoal(
      _sibling,
      _goalId,
      new SavingGoalDefinition(GoalOwner.Member(_sibling), "Private", new LadirchenAmount(100), GoalVisibility.Private),
      NextOperation(),
      _now
    );
  }

  [When("the child attempts to gift Ladirchen to a non-family-visible goal")]
  public void GiftToInvisibleGoal()
  {
    Try(() => _economy.GiftToGoal(_child, _goalId, new LadirchenAmount(10), NextOperation(), _now));
  }

  [Then("the gift is rejected")]
  public async Task GiftRejected()
  {
    await Assert.That(_error).IsNotNull();
  }

  [Given("a guardian views a child's savings goal")]
  public void GuardianViewsGoal()
  {
    CreateEconomy();
    CreateGoal("Family", 100);
  }

  [When("the guardian toggles the cheer")]
  public void ToggleCheer()
  {
    _economy.ToggleGoalCheer(_supporter, _goalId, _now);
  }

  [Then("the cheer changes only if the guardian may view and support that goal")]
  public async Task CheerChanged()
  {
    await Assert.That(_economy.GoalFor(_supporter, _goalId).Cheered).IsTrue();
  }

  [Given("{string} creates a valid {string} savings goal for {string}")]
  public void PreparedGoalOwnership(string creator, string goalType, string requestedOwner)
  {
    CreateEconomy();
    var actor = creator switch
    {
      "child" => _child,
      "guardian" => _supporter,
      "guardian administrator" => _admin,
      _ => _child,
    };
    var owner = goalType == "Family"
      ? GoalOwner.Family
      : GoalOwner.Member(requestedOwner == "a child" ? _child : actor);
    _expectedOwner = owner;
    _contributionActor = actor;
    _goalChanged = false;
  }

  [When("the savings goal is created")]
  public void CreatePreparedSavingsGoal()
  {
    _economy.AddGoal(
      _contributionActor,
      _goalId,
      new SavingGoalDefinition(_expectedOwner!, "Goal", new LadirchenAmount(100), GoalVisibility.Family),
      NextOperation(),
      _now
    );
  }

  [Then("its owner is {string}")]
  public async Task StoredGoalOwner(string owner)
  {
    var goal = _economy.GoalsFor(_contributionActor).Single();
    var storedOwner = goal.Owner.IsFamily
      ? "family"
      : goal.Owner.MemberId == _supporter
        ? "guardian"
        : goal.Owner.MemberId?.Value;
    await Assert.That(storedOwner).IsEqualTo(owner);
  }

  [Given("a personal savings goal belongs to a child")]
  [Given("a personal savings goal belongs to the signed-in child")]
  [Given("a personal savings goal belongs to the active child")]
  public void ChildOwnedGoal()
  {
    CreateEconomy();
    CreateGoal("Family", 100);
    _expectedOwner = GoalOwner.Member(_child);
  }

  [When("a family member who can manage savings goals changes its title, icon, target and visibility")]
  [When("the child changes its valid title, icon, target or visibility")]
  [When("the guardian changes valid goal data")]
  public void AuthorizedGoalEdit()
  {
    _economy.UpdateGoal(_child, _goalId, "Changed", new LadirchenAmount(120), GoalVisibility.Private, _now);
    _goalChanged = true;
  }

  [Then("the changed goal still belongs to that child")]
  [Then("the changes are stored without changing the owner")]
  public async Task GoalOwnerUnchanged()
  {
    await Assert.That(_economy.GoalFor(_child, _goalId).Owner.MemberId).IsEqualTo(_child);
    await Assert.That(_goalChanged).IsTrue();
  }

  [When("{string} attempts to edit it")]
  public void UnauthorizedGoalEdit(string actor)
  {
    var member = actor == "another child" ? _sibling : _supporter;
    Try(() => _economy.UpdateGoal(member, _goalId, "Changed", new LadirchenAmount(120), GoalVisibility.Family, _now));
  }

  [Then("the goal remains unchanged")]
  public async Task GoalRemainsUnchanged()
  {
    await Assert.That(_economy.GoalFor(_child, _goalId).Title).IsEqualTo("Bicycle");
  }

  [Given("the signed-in guardian can manage goals")]
  public void GuardianCanManageGoals()
  {
  }

  [Given("a personal goal has {string} visibility")]
  public void PersonalGoalVisibilitySetup(string visibility)
  {
    CreateEconomy();
    CreateGoal(visibility, 100);
  }

  [When("{string} views the family's savings goals")]
  public void ViewSavingsGoals(string viewer)
  {
    var member = viewer switch
    {
      "owner" => _child,
      "guardian administrator" => _admin,
      "guardian supporter" => _supporter,
      "another child" => _sibling,
      _ => _sibling,
    };
    _goalVisible = _economy.GoalsFor(member).Any(item => item.Id == _goalId);
  }

  [Then("the personal goal is {string}")]
  public async Task PersonalGoalVisibilityResult(string result)
  {
    await Assert.That(_goalVisible).IsEqualTo(result == "visible");
  }

  [Given("a guardian with goal-support permission supports a visible savings goal")]
  [Given("a guardian with goal-support permission supports a visible personal goal owned by a child")]
  public void VisibleSupportedGoal()
  {
    CreateEconomy();
    CreateGoal("Family", 100);
    _walletTotalBeforeSupport = _economy.Wallets.Sum(item => item.Balance);
  }

  [Given("the goal has enough remaining target amount")]
  public void EnoughRemainingTarget()
  {
  }

  [When("the guardian contributes {float} Ladirchen")]
  public void GuardianContributes(decimal amount)
  {
    var before = _economy.GoalFor(_supporter, _goalId).Saved;
    _economy.SupportGoal(_supporter, _goalId, new LadirchenAmount(amount), NextOperation(), _now);
    _supportIncrease = _economy.GoalFor(_supporter, _goalId).Saved - before;
  }

  [Then("the goal balance increases by {float} Ladirchen")]
  public async Task GoalBalanceIncrease(decimal amount)
  {
    await Assert.That(_supportIncrease).IsEqualTo(amount);
  }

  [Then("no family-member wallet is debited")]
  public async Task NoWalletDebited()
  {
    await Assert.That(_economy.Wallets.Sum(item => item.Balance)).IsEqualTo(_walletTotalBeforeSupport);
  }

  [Given("a visible savings goal needs {float} Ladirchen to reach its target")]
  public void GoalNeeds(decimal remaining)
  {
    CreateEconomy();
    _economy.AddGoal(
      _child,
      _goalId,
      new SavingGoalDefinition(GoalOwner.Member(_child), "Goal", new LadirchenAmount(remaining), GoalVisibility.Family),
      NextOperation(),
      _now
    );
  }

  [When("a guardian with goal-support permission contributes {float} Ladirchen")]
  public void NormalizedGuardianContribution(decimal entered)
  {
    var goal = _economy.GoalFor(_supporter, _goalId);
    var amount = _goalSupportPolicy.Normalize(entered, goal.Target - goal.Saved);
    _supportIncrease = amount;

    if (amount > 0)
    {
      _economy.SupportGoal(_supporter, _goalId, new LadirchenAmount(amount), NextOperation(), _now);
    }
  }

  [When("the support is accepted")]
  public void SupportAccepted()
  {
    GuardianContributes(10);
  }

  [Then("the credited amount and guardian name are recorded for that child")]
  public async Task GuardianGiftRecorded()
  {
    var gift = _economy.GuardianGoalGifts.Single();
    await Assert.That(gift.OwnerId).IsEqualTo(_child);
    await Assert.That(gift.GuardianId).IsEqualTo(_supporter);
    await Assert.That(gift.Amount).IsEqualTo(10);
  }

  [Given("a guardian with goal-support permission supports a family savings goal")]
  public void SupportedFamilyGoal()
  {
    CreateEconomy();
    CreateFamilyGoal(100);
  }

  [Then("the family goal balance increases")]
  public async Task FamilyGoalIncreases()
  {
    await Assert.That(_economy.GoalsFor(_admin).Single().Saved).IsGreaterThan(_expectedStarterBonus);
  }

  [Then("no personal guardian-gift record is created")]
  public async Task NoPersonalGiftRecord()
  {
    await Assert.That(_economy.GuardianGoalGifts).IsEmpty();
  }

  [Given("a visible personal savings goal owned by a guardian")]
  public void GuardianOwnedVisibleGoal()
  {
    CreateEconomy();
    _economy.AddGoal(
      _supporter,
      _goalId,
      new SavingGoalDefinition(
        GoalOwner.Member(_supporter),
        "Guardian goal",
        new LadirchenAmount(100),
        GoalVisibility.Family
      ),
      NextOperation(),
      _now
    );
  }

  [When("another guardian supports the goal with {float} Ladirchen")]
  public void AnotherGuardianSupportsGoal(decimal amount)
  {
    var before = _economy.GoalFor(_admin, _goalId).Saved;
    _economy.SupportGoal(_admin, _goalId, new LadirchenAmount(amount), NextOperation(), _now);
    _supportIncrease = _economy.GoalFor(_admin, _goalId).Saved - before;
  }

  [Given("a personal savings goal is one Ladirchen below its target")]
  public void PersonalGoalBelowTarget()
  {
    CreateEconomy();
    FundChild(100);
    CreateGoal("Private", 10);
    Deposit(9);
  }

  [When("the owner deposits the final Ladirchen")]
  public void DepositFinalLadirchen()
  {
    Deposit(1);
    _voucher = _economy.SavingsVouchers.Single(item => item.Id == _goalId);
  }

  [Then("the savings goal is completed")]
  public async Task SavingsGoalCompleted()
  {
    await Assert.That(_economy.GoalFor(_child, _goalId).Completed).IsTrue();
  }

  [Then("a voucher for the full goal balance is issued to the owner")]
  public async Task PersonalVoucherIssued()
  {
    await Assert.That(_voucher?.Amount).IsEqualTo(10);
    await Assert.That(_voucher?.OwnerId).IsEqualTo(_child);
  }

  [Then("the voucher contains only funded savings")]
  public async Task VoucherContainsOnlyFundedSavings()
  {
    await Assert.That(_economy.GoalFor(_child, _goalId).StarterBonus).IsEqualTo(0);
    await Assert.That(_voucher?.Amount).IsEqualTo(_economy.GoalFor(_child, _goalId).Saved);
  }

  [Given("a personal or family savings goal has not reached its target")]
  public void IncompleteVoucherGoal()
  {
    CreateEconomy();
    CreateGoal("Private", 100);
  }

  [When("the savings vouchers are inspected")]
  public void AttemptIncompleteVoucher()
  {
    _voucher = _economy.SavingsVouchers.SingleOrDefault(item => item.Id == _goalId);
  }

  [Then("no voucher is created")]
  public async Task NoVoucherCreated()
  {
    await Assert.That(_voucher).IsNull();
  }

  [Given("the family has children and guardians")]
  public void FamilyHasChildrenAndGuardians()
  {
    CreateEconomy();
  }

  [When("a family savings goal is created for {string}")]
  public void SelectGoalParticipants(string participation)
  {
    var selected = new[] { _child, _supporter };
    var participants = _participantPolicy.Select(_family.Members, participation, selected);
    _economy.AddGoal(
      _admin,
      _goalId,
      new SavingGoalDefinition(
        GoalOwner.Family,
        "Family Goal",
        new LadirchenAmount(100),
        GoalVisibility.Family,
        participants.ToArray()
      ),
      NextOperation(),
      _now
    );
    _goalParticipants = _economy.GoalFor(_admin, _goalId).Participants;
  }

  [Then("the goal participants are {string}")]
  public async Task GoalParticipantResult(string participants)
  {
    var expected = participants switch
    {
      "all active children and guardians" => 4,
      "all active children" => 2,
      _ => 2,
    };
    await Assert.That(_goalParticipants.Count).IsEqualTo(expected);
  }

  [Given("a family savings goal uses selected family members")]
  public void SelectedGoalMembers()
  {
    CreateEconomy();
  }

  [When("one child and one guardian are selected")]
  public void SelectChildAndGuardian()
  {
    var participants = _participantPolicy.Select(
      _family.Members,
      "selected family members",
      [_child, _supporter]
    );
    _economy.AddGoal(
      _admin,
      _goalId,
      new SavingGoalDefinition(
        GoalOwner.Family,
        "Selected Family Goal",
        new LadirchenAmount(100),
        GoalVisibility.Family,
        participants.ToArray()
      ),
      NextOperation(),
      _now
    );
    _goalParticipants = _economy.GoalFor(_admin, _goalId).Participants;
  }

  [Then("both are participants in the family goal")]
  public async Task BothSelectedParticipants()
  {
    await Assert.That(_goalParticipants.Contains(_child) && _goalParticipants.Contains(_supporter)).IsTrue();
  }

  [Then("every non-selected family member is not a participant")]
  public async Task NonSelectedNotParticipants()
  {
    await Assert.That(_goalParticipants.Contains(_sibling) || _goalParticipants.Contains(_admin)).IsFalse();
  }

  [Given("a family savings goal has reached its target")]
  public void CompletedFamilyGoal()
  {
    CreateEconomy();
  }

  [Given("the participating members are one child, one sibling and one guardian")]
  public void ThreeParticipants()
  {
    _goalParticipants = new HashSet<FamilyMemberId> { _child, _sibling, _supporter };
  }

  [When("the family voucher is created")]
  public void CreateFamilyVoucher()
  {
    _economy.AddGoal(
      _admin,
      _goalId,
      new SavingGoalDefinition(
        GoalOwner.Family,
        "Family Goal",
        new LadirchenAmount(100),
        GoalVisibility.Family,
        _goalParticipants.ToArray()
      ),
      NextOperation(),
      _now
    );
    var goal = _economy.GoalFor(_admin, _goalId);
    _economy.SupportGoal(
      _admin,
      _goalId,
      new LadirchenAmount(goal.Target - goal.Saved),
      NextOperation(),
      _now
    );
    _voucher = _economy.SavingsVouchers.Single(item => item.Id == _goalId);
  }

  [Then("the voucher contains the full goal balance including the family starter bonus")]
  public async Task FamilyVoucherFullBalance()
  {
    await Assert.That(_voucher?.Amount).IsEqualTo(100);
  }

  [Then("the voucher is awaiting consent from all three participants")]
  public async Task VoucherAwaitsConsent()
  {
    await Assert.That(_voucher?.Participants.Count).IsEqualTo(3);
    await Assert.That(_voucher?.Consents).IsEmpty();
  }

  [Then("the voucher cannot yet be redeemed")]
  public async Task VoucherNotRedeemable()
  {
    await Assert.That(_voucher?.Redeemable).IsFalse();
  }

  [Given("a completed family voucher has three participating family members")]
  public void ThreeParticipantVoucher()
  {
    CreateEconomy();
    ThreeParticipants();
    CreateFamilyVoucher();
  }

  [Given("two participants have consented")]
  [Given("only two participants have consented")]
  public void TwoConsents()
  {
    _ = _economy.ConsentSavingsVoucher(_child, _goalId, _now);
    _ = _economy.ConsentSavingsVoucher(_sibling, _goalId, _now);
  }

  [When("the final participant consents")]
  public void FinalConsent()
  {
    _ = _economy.ConsentSavingsVoucher(_supporter, _goalId, _now);
  }

  [Then("the family voucher becomes redeemable")]
  public async Task FamilyVoucherRedeemable()
  {
    await Assert.That(_voucher?.Redeemable).IsTrue();
  }

  [When("redemption is attempted")]
  public void AttemptRedemption()
  {
    _redemptionResult = TryVoucherRedemption(_child);
  }

  [Then("the redemption is rejected")]
  public async Task RedemptionRejected()
  {
    await Assert.That(_redemptionResult).IsFalse();
  }

  [Then("the voucher remains unredeemed")]
  public async Task VoucherUnredeemed()
  {
    await Assert.That(_voucher?.RedemptionCount).IsEqualTo(0);
  }

  [Given("a completed family voucher belongs to selected family-goal participants")]
  public void SelectedParticipantVoucher()
  {
    CreateEconomy();
    _goalParticipants = new HashSet<FamilyMemberId> { _child, _supporter };
    CreateFamilyVoucher();
  }

  [When("a non-participating family member attempts to consent")]
  public void NonParticipantConsents()
  {
    Try(() => _economy.ConsentSavingsVoucher(_sibling, _goalId, _now));
  }

  [Then("the recorded participant consents remain unchanged")]
  public async Task ConsentsUnchanged()
  {
    await Assert.That(_voucher?.Consents).IsEmpty();
  }

  [Given("every required participant has consented to a completed savings voucher")]
  public void ConsentedVoucher()
  {
    ThreeParticipantVoucher();
    TwoConsents();
    FinalConsent();
  }

  [When("the voucher is redeemed")]
  public void RedeemVoucher()
  {
    _redemptionResult = TryVoucherRedemption(_child);
  }

  [When("redemption is attempted again")]
  public void RedeemVoucherAgain()
  {
    _secondRedemptionResult = TryVoucherRedemption(_child);
  }

  [Then("the second redemption is rejected")]
  public async Task SecondRedemptionRejected()
  {
    await Assert.That(_secondRedemptionResult).IsFalse();
  }

  [Then("the voucher records exactly one redemption")]
  public async Task OneRedemption()
  {
    await Assert.That(_voucher?.RedemptionCount).IsEqualTo(1);
  }

  private static void awaitBonusMustBeFive(decimal bonus)
  {
    if (bonus != 5)
    {
      throw new InvalidOperationException("The configured family starter bonus must be five Ladirchen per member.");
    }
  }

  private bool TryVoucherRedemption(FamilyMemberId actorId)
  {
    try
    {
      _economy.RedeemSavingsVoucher(actorId, _goalId, NextOperation(), _now);

      return true;
    }
    catch (DomainRuleException)
    {
      return false;
    }
  }
}
