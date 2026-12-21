--ドラグマーラのパールヴァティ・エクレシア (Dogmarra Parvati Ecclesia)
function c39774.initial_effect(c)
	--① Main Phase (HOPT), if opponent controls a monster: SS this card from hand
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,39774)
	e1:SetCondition(c39774.spcon)
	e1:SetTarget(c39774.sptg)
	e1:SetOperation(c39774.spop)
	c:RegisterEffect(e1)
	--② On Normal/Special Summon (HOPT): SS 1 "Dogmarra Vahana Albaz" (39776) from hand/Deck/GY
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SUMMON_SUCCESS)
	e2:SetCountLimit(1,39774+100)
	e2:SetTarget(c39774.pettg)
	e2:SetOperation(c39774.petop)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2b)
	--③ Sent from field to GY (HOPT): send 1 female monster from opponent's Extra Deck to GY
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_TOGRAVE)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_TO_GRAVE)
	e3:SetCountLimit(1,39774+200)
	e3:SetCondition(c39774.tgcon)
	e3:SetTarget(c39774.tgtg)
	e3:SetOperation(c39774.tgop)
	c:RegisterEffect(e3)
end
function c39774.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetFieldGroupCount(tp,0,LOCATION_MZONE)>0
end
function c39774.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39774.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end
function c39774.petfilter(c,e,tp)
	return c:IsCode(39776) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39774.pettg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c39774.petfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE)
end
function c39774.petop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39774.petfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,tp)
	local tc=g:GetFirst()
	if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.Trigger(c,"callPet",c,0,c)
	end
end
function c39774.tgcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsPreviousLocation(LOCATION_ONFIELD)
end
function c39774.exfemfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToGrave()
end
function c39774.tgtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39774.exfemfilter,tp,0,LOCATION_EXTRA,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,1-tp,LOCATION_EXTRA)
end
function c39774.tgop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local exg=Duel.GetFieldGroup(tp,0,LOCATION_EXTRA)
	if #exg==0 then return end
	Duel.ConfirmCards(tp,exg)
	local fem=exg:Filter(c39774.exfemfilter,nil)
	if #fem>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local sg=fem:Select(tp,1,1,nil)
		local tc=sg:GetFirst()
		if tc and Duel.SendtoGrave(tc,REASON_EFFECT)>0 then
			-- JP ERB 戦破壊→墓地 is flavor text only (no EROTIC_MOVE)
		end
	end
	Duel.ShuffleExtra(1-tp)
end
