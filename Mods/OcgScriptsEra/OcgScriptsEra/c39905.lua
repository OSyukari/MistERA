--ィークギア・リムズカットサンドバッグ (MadMachine Limbs Cut Sandbag)
function c39905.initial_effect(c)
	Era.MachineDefeated(c)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	--① Hand/GY (HOPT): if you control a MadMachine card, SS this (cannot be used as material)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	e1:SetCountLimit(1,39905)
	e1:SetCondition(c39905.spcon)
	e1:SetTarget(c39905.sptg)
	e1:SetOperation(c39905.spop)
	c:RegisterEffect(e1)
	--② Taunt (must be attacked) & 0 battle damage to you from battles involving this card
	local e2a=Effect.CreateEffect(c)
	e2a:SetType(EFFECT_TYPE_FIELD)
	e2a:SetCode(EFFECT_CANNOT_SELECT_BATTLE_TARGET)
	e2a:SetRange(LOCATION_MZONE)
	e2a:SetTargetRange(0,LOCATION_MZONE)
	e2a:SetValue(function(e,tc) return tc~=e:GetHandler() end)
	c:RegisterEffect(e2a)
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_SINGLE)
	e2b:SetCode(EFFECT_AVOID_BATTLE_DAMAGE)
	e2b:SetValue(1)
	c:RegisterEffect(e2b)
	--③ Start of either Battle Phase: opp Female monsters gain +1 attack, become Attack Position, must attack (and arouse)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_BATTLE_START)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetCondition(c39905.bpcon)
	e3:SetOperation(c39905.bpop)
	c:RegisterEffect(e3)
end
function c39905.mmfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_MAD_MACHINE)
end
function c39905.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(c39905.mmfilter,tp,LOCATION_ONFIELD,0,1,nil)
end
function c39905.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39905.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.CannotBeMaterial(c,c)
	end
end
function c39905.bpcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,0,LOCATION_MZONE,1,nil)
end
function c39905.bpop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(Era.FemaleFilter,tp,0,LOCATION_MZONE,nil)
	if #g==0 then return end
	for tc in aux.Next(g) do
		if tc:IsDefensePos() then
			Duel.ChangePosition(tc,POS_FACEUP_ATTACK)
		end
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_EXTRA_ATTACK)
		e1:SetValue(1)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		tc:RegisterEffect(e1)
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_SINGLE)
		e2:SetCode(EFFECT_MUST_ATTACK)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		tc:RegisterEffect(e2)
		Era.GrantTouch(tc)
		Era.SetStatus(tc,ERA_FLAG_NAKED)
		Era.SetStatus(tc,ERA_FLAG_MIND_CONTROLLED,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		Era.SetAroused(tc,c,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END,true,c)
		Era.Trigger(c,"provoke",tc,0,c)
	end
end
