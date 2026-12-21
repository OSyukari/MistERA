--ザ・キーラー・ドラグマーラ (The Killer Dogmarra)
function c39772.initial_effect(c)
	c:EnableReviveLimit()
	--① Main Phase (HOPT): return all Spells/Traps from opponent's hand & S/T Zone to Deck, then send up to that many female monsters from opponent's Extra Deck to GY
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TODECK+CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,39772)
	e1:SetTarget(c39772.tdtg)
	e1:SetOperation(c39772.tdop)
	c:RegisterEffect(e1)
	--② Main Phase (HOPT): discard this card; SS 1 female monster from opponent's Deck/GY to opponent's field ignoring summoning conditions (effects negated)
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_HAND)
	e2:SetCountLimit(1,39772+200)
	e2:SetCost(c39772.spcost)
	e2:SetTarget(c39772.sptg)
	e2:SetOperation(c39772.spop)
	c:RegisterEffect(e2)
end
function c39772.stfilter(c)
	return c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToDeck()
end
function c39772.exfemfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToGrave()
end
function c39772.tdtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetFieldGroupCount(tp,0,LOCATION_HAND+LOCATION_SZONE)>0 end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,1-tp,LOCATION_HAND+LOCATION_SZONE)
end
function c39772.tdop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local hg=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
	if #hg>0 then
		Duel.ConfirmCards(tp,hg)
	end
	local g=Duel.GetMatchingGroup(c39772.stfilter,tp,0,LOCATION_HAND+LOCATION_SZONE,nil)
	local ct=0
	if #g>0 then
		ct=Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
	end
	if #hg>0 then Duel.ShuffleHand(1-tp) end
	if ct>0 then
		local exg=Duel.GetFieldGroup(tp,0,LOCATION_EXTRA)
		if #exg>0 then
			Duel.ConfirmCards(tp,exg)
			local fem=exg:Filter(c39772.exfemfilter,nil)
			if #fem>0 then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
				local sg=fem:Select(tp,0,math.min(ct,#fem),nil)
				if #sg>0 and Duel.SendtoGrave(sg,REASON_EFFECT)>0 then
					for mc in aux.Next(sg) do
						Era.Trigger(c,"purge",mc,0,c)
					end
				end
			end
			Duel.ShuffleExtra(1-tp)
		end
	end
end
function c39772.spcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsDiscardable() end
	Duel.SendtoGrave(c,REASON_COST+REASON_DISCARD)
end
function c39772.spfilter(c,e,tp)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP,1-tp)
end
function c39772.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c39772.spfilter,tp,0,LOCATION_DECK+LOCATION_GRAVE,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,LOCATION_DECK+LOCATION_GRAVE)
end
function c39772.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(1-tp,LOCATION_MZONE)<=0 then return end
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39772.spfilter),tp,0,LOCATION_DECK+LOCATION_GRAVE,1,1,nil,e,tp)
	local tc=g:GetFirst()
	if not tc then return end
	if Duel.SpecialSummonStep(tc,0,tp,1-tp,true,false,POS_FACEUP) then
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
		Duel.SpecialSummonComplete()
	else
		Duel.SpecialSummonComplete()
	end
end
