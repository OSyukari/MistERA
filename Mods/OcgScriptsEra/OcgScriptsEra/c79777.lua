--ドラグマーラの教育施設 (Dogmarra Educational Facility)
function c79777.initial_effect(c)
	--① Activation (HOPT): optional add 1 Level 4 or 8 LIGHT Spellcaster Female from Deck; if added, SS 1 female from opp Deck/GY to opp field (effects negated)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,79777)
	e1:SetOperation(c79777.activate)
	c:RegisterEffect(e1)
	--② Main Phase (HOPT): Tribute 1 monster from hand/field; take control & ownership of 1 face-up female monster opponent controls
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_CONTROL+CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1,79777+100)
	e2:SetCost(c79777.ctlcost)
	e2:SetTarget(c79777.ctltg)
	e2:SetOperation(c79777.ctlop)
	c:RegisterEffect(e2)
end
function c79777.thfilter(c)
	return c:IsType(TYPE_MONSTER) and (c:IsLevel(4) or c:IsLevel(8))
		and c:IsRace(RACE_SPELLCASTER) and c:IsAttribute(ATTRIBUTE_LIGHT) and Era.IsFemale(c) and c:IsAbleToHand()
end
function c79777.spfilter(c,e,tp)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP,1-tp)
end
function c79777.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(c79777.thfilter,tp,LOCATION_DECK,0,nil)
	if #g>0 and Duel.SelectYesNo(tp,1190) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local sg=g:Select(tp,1,1,nil)
		if Duel.SendtoHand(sg,nil,REASON_EFFECT)>0 then
			Duel.ConfirmCards(1-tp,sg)
			if Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
				and Duel.IsExistingMatchingCard(aux.NecroValleyFilter(c79777.spfilter),tp,0,LOCATION_DECK+LOCATION_GRAVE,1,nil,e,tp) then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
				local og=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c79777.spfilter),tp,0,LOCATION_DECK+LOCATION_GRAVE,1,1,nil,e,tp)
				local tc=og:GetFirst()
				if tc and Duel.SpecialSummonStep(tc,0,tp,1-tp,false,false,POS_FACEUP) then
					local e1=Effect.CreateEffect(c)
					e1:SetType(EFFECT_TYPE_SINGLE)
					e1:SetCode(EFFECT_DISABLE)
					e1:SetReset(RESET_EVENT+RESETS_STANDARD)
					tc:RegisterEffect(e1)
					local e2=Effect.CreateEffect(c)
					e2:SetType(EFFECT_TYPE_SINGLE)
					e2:SetCode(EFFECT_DISABLE_EFFECT)
					e2:SetValue(RESET_TURN_SET)
					e2:SetReset(RESET_EVENT+RESETS_STANDARD)
					tc:RegisterEffect(e2)
				end
				Duel.SpecialSummonComplete()
			end
		end
	end
end
function c79777.costfilter(c,tp)
	return c:IsType(TYPE_MONSTER) and c:IsReleasable() and Duel.GetMZoneCount(tp,c)>0
end
function c79777.ctlcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c79777.costfilter,tp,LOCATION_HAND+LOCATION_MZONE,0,1,nil,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g=Duel.SelectMatchingCard(tp,c79777.costfilter,tp,LOCATION_HAND+LOCATION_MZONE,0,1,1,nil,tp)
	Duel.Release(g,REASON_COST)
end
function c79777.ctltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,0,LOCATION_MZONE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_CONTROL,nil,1,1-tp,LOCATION_MZONE)
end
function c79777.ctlop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
	local g=Duel.SelectMatchingCard(tp,Era.FemaleFilter,tp,0,LOCATION_MZONE,1,1,nil)
	local tc=g:GetFirst()
	if not tc then return end
	if tc:GetOwner()~=tp then
		local copy=Era.StealOwnership(tp,tc)
		if copy and Duel.SpecialSummon(copy,0,tp,tp,true,false,POS_FACEUP)>0 then
			if tp==(EraMasterPlayer or 0) then Era.GrantTouch(copy) end
			Era.Trigger(c,"transfer",copy,0,c)
		end
	else
		if Duel.GetControl(tc,tp) then
			if tp==(EraMasterPlayer or 0) and tc:IsControler(tp) then Era.GrantTouch(tc) end
			Era.Trigger(c,"transfer",tc,0,c)
		end
	end
end
