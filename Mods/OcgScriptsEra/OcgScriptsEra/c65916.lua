-- Starting a Hot Spring Begins with Explosions!
local s,G=c65916,Era.Gehenna
function s.initial_effect(c)
	G.track()
	G.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,CATEGORY_SPECIAL_SUMMON,
		nil,nil,s.target,s.activate,nil,EFFECT_COUNT_CODE_OATH)
	local atk=Effect.CreateEffect(c)
	atk:SetType(EFFECT_TYPE_FIELD)
	atk:SetRange(LOCATION_SZONE)
	atk:SetCode(EFFECT_UPDATE_ATTACK)
	atk:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	atk:SetTarget(function(e,tc) return tc:IsSetCard(Era.SET_HOTSPRINGSDEPT) end)
	atk:SetValue(function() return G.destroyed()*200 end)
	c:RegisterEffect(atk)
	local def=atk:Clone()
	def:SetCode(EFFECT_UPDATE_DEFENSE)
	c:RegisterEffect(def)
	G.effect(c,3,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F,EVENT_DESTROYED,nil,
		CATEGORY_TOKEN,nil,nil,nil,s.replace,EFFECT_FLAG_DELAY+EFFECT_FLAG_DAMAGE_STEP)
end
function s.school()
	return Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_SZONE,LOCATION_SZONE,1,nil,106030)
		and Era.SET_GEHENNA or Era.SET_HOTSPRINGSDEPT
end
function s.filter(c,e,tp,set)
	return c:IsSetCard(set) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil,e,tp,s.school()) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
end
function s.activate(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil,e,tp,s.school()):GetFirst()
	if tc and Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP) then
		G.zero(tc,e:GetHandler())
		Duel.SpecialSummonComplete()
	end
end
function s.replace(e,tp)
	G.token(tp)
	if Duel.GetLocationCount(1-tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Card.IsCode),tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil,65916):GetFirst()
	if tc and Duel.MoveToField(tc,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then
		tc:TransferOwnershipToController()
	end
end
