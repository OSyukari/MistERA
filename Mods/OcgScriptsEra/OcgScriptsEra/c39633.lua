--烙印の隷獣フェリジット (Branded Slave-Beast Ferrijit)
function c39633.initial_effect(c)
	c:EnableCounterPermit(COUNTER_SEED,LOCATION_SZONE)
	--Rule name: also treated as "Tri-Brigade Ferrijit the Barren Blossom" (26847978)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_ADD_CODE)
	e0:SetValue(26847978)
	c:RegisterEffect(e0)
	--① Main Phase (HOPT), in hand/MZone: place in S/T Zone as Seedbag Continuous Spell + 1 Seed Counter per Male on field
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_COUNTER)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND+LOCATION_MZONE)
	e1:SetCountLimit(1,39633)
	e1:SetTarget(c39633.pltg)
	e1:SetOperation(c39633.plop)
	c:RegisterEffect(e1)
	--② Either turn (Quick Effect, HOPT) while Seedbag in S/T Zone: SS 1 Lv6+ "Bystial" from hand/Deck, then remove 1 Seed Counter (or destroy self)
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1,39633+200000000)
	e2:SetCondition(c39633.spcon)
	e2:SetTarget(c39633.sptg)
	e2:SetOperation(c39633.spop)
	c:RegisterEffect(e2)
	--③ Mandatory End Phase while Seedbag in S/T Zone: add 1 Seed Counter per Male on field; if 2+, send 1 "Tri-Brigade Kitt" (56196385) from Deck to GY
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_COUNTER+CATEGORY_TOGRAVE)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCountLimit(1)
	e3:SetCondition(c39633.spcon)
	e3:SetOperation(c39633.epop)
	c:RegisterEffect(e3)
end
function c39633.PlaceAsSeedbag(c,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return false end
	if not Duel.MoveToField(c,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then return false end
	local e1=Effect.CreateEffect(c)
	e1:SetCode(EFFECT_CHANGE_TYPE)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
	e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
	c:RegisterEffect(e1)
	c:RegisterFlagEffect(ERA_FLAG_SEEDBAG,RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET,0,1)
	return true
end
function c39633.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 end
end
function c39633.plop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	if c39633.PlaceAsSeedbag(c,tp) then
		local males=Duel.GetMatchingGroup(Era.MaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
		if #males>0 then
			c:AddCounter(COUNTER_SEED,#males)
			-- JP L190 prints once before looping over field males; EraDuelEvents fans out duelTargets with skipOpening.
			Era.Trigger(c,"place",males,#males,c)
		end
	end
end
function c39633.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Era.IsSeedbag(e:GetHandler())
end
function c39633.bysfilter(c,e,tp)
	return c:IsSetCard(SET_BYSTIAL) and c:IsType(TYPE_MONSTER) and c:IsLevelAbove(6)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39633.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c39633.bysfilter,tp,LOCATION_HAND+LOCATION_DECK,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_DECK)
end
function c39633.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,c39633.bysfilter,tp,LOCATION_HAND+LOCATION_DECK,0,1,1,nil,e,tp)
	if #g>0 and Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)>0 then
		-- Pass pre-removal Seed Counter count so EraDuel_39633_birth prints L228 when 0 (destroyed).
		Era.Trigger(c,"birth",c,c:GetCounter(COUNTER_SEED),c)
		if c:GetCounter(COUNTER_SEED)>0 then
			c:RemoveCounter(tp,COUNTER_SEED,1,REASON_EFFECT)
		else
			Duel.Destroy(c,REASON_EFFECT)
		end
	end
end
function c39633.kittfilter(c)
	return c:IsCode(56196385) and c:IsAbleToGrave()
end
function c39633.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not Era.IsSeedbag(c) then return end
	local males=Duel.GetMatchingGroup(Era.MaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	if #males>0 then
		c:AddCounter(COUNTER_SEED,#males)
		-- JP L247 prints once before looping over field males; EraDuelEvents fans out duelTargets with skipOpening.
		Era.Trigger(c,"place",males,#males,c)
	end
	if c:GetCounter(COUNTER_SEED)>=2 and Duel.IsExistingMatchingCard(c39633.kittfilter,tp,LOCATION_DECK,0,1,nil) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local g=Duel.SelectMatchingCard(tp,c39633.kittfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then Duel.SendtoGrave(g,REASON_EFFECT) end
	end
end
