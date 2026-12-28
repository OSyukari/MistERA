--烙印の隷獣キット (Branded Slave-Beast Kitt)
function c39634.initial_effect(c)
	c:EnableCounterPermit(COUNTER_SEED,LOCATION_SZONE)
	--Rule name: also treated as "Tri-Brigade Kitt" (56196385)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_ADD_CODE)
	e0:SetValue(56196385)
	c:RegisterEffect(e0)
	--① Main Phase (HOPT): Tribute this card from hand/MZone; SS 1 Lv3+ "Bystial" from Deck/GY
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND+LOCATION_MZONE)
	e1:SetCountLimit(1,39634)
	e1:SetCost(c39634.sp1cost)
	e1:SetTarget(c39634.sp1tg)
	e1:SetOperation(c39634.sp1op)
	c:RegisterEffect(e1)
	--② Either turn (Quick Effect, HOPT) while Seedbag in S/T Zone: SS 1 Lv4+ "Bystial" from hand/Deck, remove 1 Seed Counter (or destroy self)
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1,39634+200000000)
	e2:SetCondition(c39634.sp2con)
	e2:SetTarget(c39634.sp2tg)
	e2:SetOperation(c39634.sp2op)
	c:RegisterEffect(e2)
	--③ Sent to GY (HOPT): place 1 "Tri-Brigade Kitt" and up to 1 "Tri-Brigade Ferrijit" from your GY into S/T Zone as Seedbags + 1 Seed Counter each per Male on field
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_COUNTER)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_TO_GRAVE)
	e3:SetCountLimit(1,39634+201000000)
	e3:SetTarget(c39634.pltg)
	e3:SetOperation(c39634.plop)
	c:RegisterEffect(e3)
end
function c39634.sp1cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsReleasable() and Duel.GetMZoneCount(tp,c)>0 end
	Duel.Release(c,REASON_COST)
end
function c39634.bys3filter(c,e,tp)
	return c:IsSetCard(SET_BYSTIAL) and c:IsType(TYPE_MONSTER) and c:IsLevelAbove(3)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39634.sp1tg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39634.bys3filter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function c39634.sp1op(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39634.bys3filter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP) end
end
function c39634.sp2con(e,tp,eg,ep,ev,re,r,rp)
	return Era.IsSeedbag(e:GetHandler())
end
function c39634.bys4filter(c,e,tp)
	return c:IsSetCard(SET_BYSTIAL) and c:IsType(TYPE_MONSTER) and c:IsLevelAbove(4)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39634.sp2tg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c39634.bys4filter,tp,LOCATION_HAND+LOCATION_DECK,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_DECK)
end
function c39634.sp2op(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,c39634.bys4filter,tp,LOCATION_HAND+LOCATION_DECK,0,1,1,nil,e,tp)
	if #g>0 and Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)>0 then
		-- Pass pre-removal Seed Counter count so EraDuel_39634_birth prints L210 when 0 (destroyed).
		Era.Trigger(c,"birth",c,c:GetCounter(COUNTER_SEED),c)
		if c:GetCounter(COUNTER_SEED)>0 then
			c:RemoveCounter(tp,COUNTER_SEED,1,REASON_EFFECT)
		else
			Duel.Destroy(c,REASON_EFFECT)
		end
	end
end
function c39634.PlaceAsSeedbag(tc,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return false end
	if not Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then return false end
	local e1=Effect.CreateEffect(tc)
	e1:SetCode(EFFECT_CHANGE_TYPE)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
	e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
	tc:RegisterEffect(e1)
	tc:RegisterFlagEffect(ERA_FLAG_SEEDBAG,RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET,0,1)
	return true
end
function c39634.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_GRAVE,0,1,nil,56196385) end
end
function c39634.plop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local g1=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Card.IsCode),tp,LOCATION_GRAVE,0,1,1,nil,56196385)
	local placed=Group.CreateGroup()
	local kitt=g1:GetFirst()
	if kitt and c39634.PlaceAsSeedbag(kitt,tp) then
		placed:AddCard(kitt)
	end
	if Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(aux.NecroValleyFilter(Card.IsCode),tp,LOCATION_GRAVE,0,1,nil,26847978)
		and Duel.SelectYesNo(tp,1152) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
		local g2=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Card.IsCode),tp,LOCATION_GRAVE,0,1,1,nil,26847978)
		local ferr=g2:GetFirst()
		if ferr and c39634.PlaceAsSeedbag(ferr,tp) then
			placed:AddCard(ferr)
		end
	end
	local males=Duel.GetMatchingGroup(Era.MaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	if #placed>0 and #males>0 then
		for tc in aux.Next(placed) do
			tc:AddCounter(COUNTER_SEED,#males)
			-- JP L239/L282 prints once per placed Seedbag before looping over field males; EraDuelEvents fans out duelTargets with skipOpening.
			Era.Trigger(c,"seed",males,#males,tc)
		end
	end
end
