-- Even at the Cost of Life for That Taste
local s,G=c65915,Era.Gehenna
function s.initial_effect(c)
	G.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,CATEGORY_DESTROY,
		nil,nil,s.target,s.activate,nil,EFFECT_COUNT_CODE_OATH)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD)
	e:SetCode(EFFECT_IMMUNE_EFFECT)
	e:SetRange(LOCATION_SZONE)
	e:SetTargetRange(LOCATION_MZONE,0)
	e:SetTarget(function(e,tc) return tc:IsSetCard(Era.SET_GOURMETRESEARCH) and G.changed(tc) end)
	e:SetValue(function(e,re) return re:IsActiveType(TYPE_SPELL+TYPE_TRAP) end)
	c:RegisterEffect(e)
	G.effect(c,3,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_DESTROYED,nil,
		CATEGORY_SPECIAL_SUMMON,nil,nil,s.sptg,s.spop,EFFECT_FLAG_DELAY+EFFECT_FLAG_DAMAGE_STEP)
end
function s.filter(c)
	return c:IsSetCard(Era.SET_GOURMETRESEARCH) and c:IsType(TYPE_MONSTER) and c:IsDestructable()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,tp,LOCATION_DECK)
end
function s.activate(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then Duel.Destroy(g,REASON_EFFECT) end
end
function s.revive(c,e,tp)
	return c:IsSetCard(Era.SET_GEHENNA) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and
		Duel.IsExistingMatchingCard(s.revive,tp,LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_GRAVE)
end
function s.spop(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.revive),tp,LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP) end
end
