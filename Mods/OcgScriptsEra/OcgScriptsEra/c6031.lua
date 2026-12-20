-- Prefect Team Chinatsu
local s,G=c6031,Era.Gehenna
function s.initial_effect(c)
	G.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_HAND,CATEGORY_SEARCH+CATEGORY_TOHAND,
		nil,s.cost,s.target,s.search)
	G.effect(c,2,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,EVENT_DESTROYED,LOCATION_GRAVE,
		CATEGORY_SPECIAL_SUMMON,s.condition,s.discard,s.sptg,s.spop,EFFECT_FLAG_DELAY)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsDiscardable() end
	Duel.SendtoGrave(e:GetHandler(),REASON_COST+REASON_DISCARD)
end
function s.filter(c)
	return c:IsSetCard(Era.SET_PREFECTTEAM) and c:IsType(TYPE_MONSTER) and not c:IsCode(6031) and c:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.search(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
end
function s.destroyed(c,tp,code)
	return c:IsPreviousLocation(LOCATION_MZONE) and c:GetPreviousControler()==tp and (not code or c:IsCode(code))
end
function s.condition(e,tp,eg)
	return Duel.GetTurnPlayer()==tp and eg:IsExists(s.destroyed,1,nil,tp)
end
function s.discard(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,nil) end
	Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_COST+REASON_DISCARD)
end
function s.partner(c,e,tp,eg)
	return eg:IsExists(s.destroyed,1,nil,tp,c:GetCode()) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.space(tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>=2 and not Duel.IsPlayerAffectedByEffect(tp,59822133)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return s.space(tp) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
		and Duel.IsExistingMatchingCard(s.partner,tp,LOCATION_GRAVE,0,1,c,e,tp,eg) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,2,tp,LOCATION_GRAVE)
end
function s.spop(e,tp,eg)
	local c=e:GetHandler()
	local lock=Effect.CreateEffect(c)
	lock:SetType(EFFECT_TYPE_FIELD)
	lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	lock:SetTargetRange(1,0)
	lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	lock:SetTarget(function(e,tc) return tc:IsLocation(LOCATION_EXTRA) and not tc:IsType(TYPE_XYZ) end)
	lock:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(lock,tp)
	if not c:IsRelateToEffect(e) or not c:IsCanBeSpecialSummoned(e,0,tp,false,false) or not s.space(tp) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.partner),tp,LOCATION_GRAVE,0,1,1,c,e,tp,eg)
	if #g==0 then return end
	g:AddCard(c)
	for tc in aux.Next(g) do
		if Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP) then
			G.single(tc,c,EFFECT_DISABLE)
			G.single(tc,c,EFFECT_DISABLE_EFFECT)
			G.zero(tc,c)
			Era.BASetCost(tc,6)
		end
	end
	Duel.SpecialSummonComplete()
end
