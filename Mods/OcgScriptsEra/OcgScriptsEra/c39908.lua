--ィークギア・リトセントエスコートノイド (MadMachine Reticent Escortnoid)
function c39908.initial_effect(c)
	Era.MachineEnd(c)
	Era.MachineDefeated(c)
	c:EnableReviveLimit()
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	aux.AddFusionProcMix(c,true,true,c39908.mat1,c39908.mat2)
	--Alt Extra Deck Summon (HOPT): Tribute 1 MadMachine + 1 Female Machine you control -> SS in Defense
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_RELEASE+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCountLimit(1,39908)
	e0:SetTarget(c39908.exstg)
	e0:SetOperation(c39908.exsop)
	c:RegisterEffect(e0)
	--① While face-up Defense: taunt, once per turn cannot be destroyed by battle/effect, can attack in Defense using DEF
	local e1a=Effect.CreateEffect(c)
	e1a:SetType(EFFECT_TYPE_FIELD)
	e1a:SetCode(EFFECT_CANNOT_SELECT_BATTLE_TARGET)
	e1a:SetRange(LOCATION_MZONE)
	e1a:SetTargetRange(0,LOCATION_MZONE)
	e1a:SetCondition(function(e) return e:GetHandler():IsDefensePos() end)
	e1a:SetValue(function(e,tc) return tc~=e:GetHandler() end)
	c:RegisterEffect(e1a)
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_SINGLE)
	e1b:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1b:SetRange(LOCATION_MZONE)
	e1b:SetCode(EFFECT_INDESTRUCTABLE_COUNT)
	e1b:SetCountLimit(1)
	e1b:SetCondition(function(e) return e:GetHandler():IsDefensePos() end)
	e1b:SetValue(function(e,re,r,rp) return (r&(REASON_BATTLE+REASON_EFFECT))~=0 end)
	c:RegisterEffect(e1b)
	local e1c=Effect.CreateEffect(c)
	e1c:SetType(EFFECT_TYPE_SINGLE)
	e1c:SetCode(EFFECT_DEFENSE_ATTACK)
	e1c:SetValue(1)
	c:RegisterEffect(e1c)
	--② On opp attack declaration (HOPT): banish 1 Female Machine from your GY -> negate attack & change attacker to Defense
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_POSITION)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_ATTACK_ANNOUNCE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,39908+100)
	e2:SetCondition(function(e,tp) return Duel.GetAttacker():IsControler(1-tp) end)
	e2:SetCost(c39908.atkcost)
	e2:SetOperation(c39908.atkop)
	c:RegisterEffect(e2)
	--③ Quick (HOPT): when opp activates S/T, send 1 MadMachine card from hand to GY -> negate activation
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_NEGATE)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_CHAINING)
	e3:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,39908+200)
	e3:SetCondition(c39908.negcon)
	e3:SetCost(c39908.negcost)
	e3:SetTarget(c39908.negtg)
	e3:SetOperation(c39908.negop)
	c:RegisterEffect(e3)
end
function c39908.mat1(c)
	return c:IsSetCard(SET_MAD_MACHINE)
end
function c39908.mat2(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c39908.rel1(c,tp)
	return c:IsFaceup() and c:IsSetCard(SET_MAD_MACHINE) and c:IsReleasableByEffect()
		and Duel.IsExistingMatchingCard(c39908.rel2,tp,LOCATION_MZONE,0,1,c)
end
function c39908.rel2(c)
	return c:IsFaceup() and c:IsRace(RACE_MACHINE) and Era.IsFemale(c) and c:IsReleasableByEffect()
end
function c39908.exstg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP_DEFENSE)
		and Duel.IsExistingMatchingCard(c39908.rel1,tp,LOCATION_MZONE,0,1,nil,tp) end
	Duel.SetOperationInfo(0,CATEGORY_RELEASE,nil,2,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39908.exsop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g1=Duel.SelectMatchingCard(tp,c39908.rel1,tp,LOCATION_MZONE,0,1,1,nil,tp)
	local tc=g1:GetFirst()
	if not tc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g2=Duel.SelectMatchingCard(tp,c39908.rel2,tp,LOCATION_MZONE,0,1,1,tc)
	if #g2==0 then return end
	g1:Merge(g2)
	if Duel.Release(g1,REASON_EFFECT)==2 and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0 then
		if Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP_DEFENSE)>0 then
			c:CompleteProcedure()
			if tc:GetFlagEffect(ERA_FLAG_ORIGIN_CODE)>0 then Era.MachineIntake(c,tc) end
		end
	end
end
function c39908.rmfilter(c)
	return c:IsRace(RACE_MACHINE) and Era.IsFemale(c) and c:IsAbleToRemoveAsCost()
end
function c39908.atkcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39908.rmfilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,c39908.rmfilter,tp,LOCATION_GRAVE,0,1,1,nil)
	Duel.Remove(g,POS_FACEUP,REASON_COST)
end
function c39908.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local a=Duel.GetAttacker()
	if Duel.NegateAttack() and a and a:IsRelateToBattle() and a:IsAttackPos() and a:IsCanChangePosition() then
		Duel.ChangePosition(a,POS_FACEUP_DEFENSE)
		Era.Trigger(c,"stopattack",a,0,c)
	end
end
function c39908.negcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==1-tp and re:IsActiveType(TYPE_SPELL+TYPE_TRAP) and re:IsHasType(EFFECT_TYPE_ACTIVATE) and Duel.IsChainNegatable(ev)
end
function c39908.tgfilter(c)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsAbleToGraveAsCost()
end
function c39908.negcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39908.tgfilter,tp,LOCATION_HAND,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,c39908.tgfilter,tp,LOCATION_HAND,0,1,1,nil)
	Duel.SendtoGrave(g,REASON_COST)
end
function c39908.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
end
function c39908.negop(e,tp,eg,ep,ev,re,r,rp)
	Duel.NegateActivation(ev)
end
