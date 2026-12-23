--ドラゴンメイドの夜のお仕置き (Dragonmaid's Nightly Punishment)
function c99690.initial_effect(c)
	--Activate Continuous Trap
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	--① End Phase: return all "Dragonmaid" Xyz in GY to Extra Deck; apply cumulative effects
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(99690,0))
	e1:SetCategory(CATEGORY_TOEXTRA+CATEGORY_RECOVER+CATEGORY_TODECK+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e1:SetCode(EVENT_PHASE+PHASE_END)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCountLimit(1,99690)
	e1:SetTarget(c99690.eptg)
	e1:SetOperation(c99690.epop)
	c:RegisterEffect(e1)
	--② If sent to GY: place 1 "Dragonmaid's Nightly Punishment" from GY face-up on your field
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(99690,1))
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_TO_GRAVE)
	e2:SetCountLimit(1,99690+100000)
	e2:SetTarget(c99690.pltg)
	e2:SetOperation(c99690.plop)
	c:RegisterEffect(e2)
end
function c99690.xyzfilter(c)
	return c:IsSetCard(SET_DRAGONMAID) and c:IsType(TYPE_XYZ) and c:IsAbleToExtra()
end
function c99690.eptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c99690.xyzfilter,tp,LOCATION_GRAVE,0,1,nil) end
	local g=Duel.GetMatchingGroup(c99690.xyzfilter,tp,LOCATION_GRAVE,0,nil)
	Duel.SetOperationInfo(0,CATEGORY_TOEXTRA,g,#g,0,0)
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,#g*600)
end
function c99690.tdfilter(c)
	return c:IsSetCard(SET_DRAGONMAID) and (c:IsFaceup() or c:IsLocation(LOCATION_GRAVE)) and c:IsAbleToDeck()
end
function c99690.spfilter(c,e,tp)
	return c:IsSetCard(SET_DRAGONMAID) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c99690.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(c99690.xyzfilter),tp,LOCATION_GRAVE,0,nil)
	if #g==0 then return end
	local ct=Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
	if ct<=0 then return end
	-- ERB 99690 L128-143: punish every recovered Dragonmaid Xyz individually (preserving stored identity).
	local og=Duel.GetOperatedGroup()
	for tc in aux.Next(og) do
		Era.Trigger(c,"punish",tc,ct,tc)
	end
	--● 1+: recover 600 LP per returned Xyz
	if ct>=1 then
		Duel.Recover(tp,ct*600,REASON_EFFECT)
	end
	--● 2+: shuffle up to ct "Dragonmaid" cards from GY/banishment into Deck
	if ct>=2 then
		local tg=Duel.GetMatchingGroup(aux.NecroValleyFilter(c99690.tdfilter),tp,LOCATION_GRAVE+LOCATION_REMOVED,0,nil)
		if #tg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
			local sg=tg:Select(tp,1,math.min(ct,#tg),nil)
			Duel.SendtoDeck(sg,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
		end
	end
	--● 4+: SS 1 "Dragonmaid" monster from Deck
	if ct>=4 and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		local spg=Duel.GetMatchingGroup(c99690.spfilter,tp,LOCATION_DECK,0,nil,e,tp)
		if #spg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local sg=spg:Select(tp,1,1,nil)
			Duel.SpecialSummon(sg,0,tp,tp,false,false,POS_FACEUP)
		end
	end
end
function c99690.plfilter(c,tp)
	return c:IsCode(99690) and not c:IsForbidden() and c:CheckUniqueOnField(tp)
end
function c99690.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(c99690.plfilter,tp,LOCATION_GRAVE,0,1,nil,tp) end
end
function c99690.plop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c99690.plfilter),tp,LOCATION_GRAVE,0,1,1,nil,tp)
	local tc=g:GetFirst()
	if tc then
		Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true)
	end
end
