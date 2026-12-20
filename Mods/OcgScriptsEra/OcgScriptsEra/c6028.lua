-- Gourmet Research Society President Haruna
local s,G=c6028,Era.Gehenna
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,aux.FilterBoolFunction(Card.IsRace,RACE_FIEND),6,2)
	G.effect(c,1,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_SPSUMMON_SUCCESS,nil,CATEGORY_DESTROY,
		function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_XYZ) end,nil,s.target,s.destroy,EFFECT_FLAG_DELAY)
	G.effect(c,2,EFFECT_TYPE_QUICK_O,EVENT_CHAINING,LOCATION_MZONE,CATEGORY_NEGATE+CATEGORY_DESTROY+CATEGORY_SPECIAL_SUMMON,
		s.condition,G.detach,s.negtg,s.negate,EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDestructable,tp,LOCATION_HAND+LOCATION_ONFIELD,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,tp,LOCATION_HAND+LOCATION_ONFIELD)
end
function s.destroy(e,tp)
	if not G.destroyOwn(tp) then return end
	local g=Duel.GetMatchingGroup(Card.IsType,1-tp,LOCATION_HAND+LOCATION_ONFIELD,0,nil,TYPE_MONSTER)
	if #g==0 then return end
	local highest=g:GetMaxGroup(Card.GetAttack)
	Duel.Hint(HINT_SELECTMSG,1-tp,HINTMSG_DESTROY)
	Duel.Destroy(highest:Select(1-tp,1,1,nil),REASON_EFFECT)
end
function s.condition(e,tp,eg,ep,ev,re)
	return Duel.GetTurnPlayer()~=tp and re:IsActiveType(TYPE_MONSTER) and Duel.IsChainNegatable(ev)
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_ONFIELD) end
	if chk==0 then return Duel.IsExistingTarget(nil,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectTarget(tp,nil,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.revive(c,e,tp)
	return c:IsSetCard(Era.SET_GOURMETRESEARCH) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.negate(e,tp,eg,ep,ev)
	local tc=Duel.GetFirstTarget()
	if not Duel.NegateActivation(ev) or not tc:IsRelateToEffect(e) then return end
	local changed,atk=G.changed(tc),tc:GetAttack()
	if Duel.Destroy(tc,REASON_EFFECT)==0 or not changed or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.revive),tp,LOCATION_GRAVE,0,nil,e,tp)
	if #g==0 or not Duel.SelectYesNo(tp,aux.Stringid(6028,2)) then return end
	Duel.BreakEffect()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sc=g:Select(tp,1,1,nil):GetFirst()
	if Duel.SpecialSummonStep(sc,0,tp,tp,false,false,POS_FACEUP) then
		G.single(sc,e:GetHandler(),EFFECT_UPDATE_ATTACK,atk)
		Duel.SpecialSummonComplete()
	end
end
