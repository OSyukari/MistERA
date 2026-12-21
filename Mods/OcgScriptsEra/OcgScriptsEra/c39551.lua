-- Anusphere - Big Tail
local s,id=c39551,39551
function s.initial_effect(c)
	local T=Era.Anusphere
	T.union(c,id,s.release,function() end)
	T.equipEffect(c,EFFECT_INDESTRUCTABLE_BATTLE,1)
	T.equipEffect(c,EFFECT_INDESTRUCTABLE_EFFECT,1)
end
function s.winda(tc,e,tp)
	return tc:IsCode(54455435) and tc:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.release(c,tp,tc,e)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0
		or not Duel.IsExistingMatchingCard(s.winda,tp,LOCATION_DECK,0,1,nil,e,tp)
		or not Duel.SelectYesNo(tp,aux.Stringid(id,0)) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,s.winda,tp,LOCATION_DECK,0,1,1,nil,e,tp)
	Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
end
