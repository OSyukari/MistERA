local s,id,T=c99702,99702,Era.Tentacle
function s.initial_effect(c)
	T.trap(c)
	T.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_ATTACK_ANNOUNCE,nil,s.alarm,s.ready,T.deployed)
end
function s.filter(c,e,tp)
	if not T.monster(c) or not c:IsCanBeSpecialSummoned(e,0,tp,false,false) then return false end
	if c:IsLocation(LOCATION_EXTRA) then return c:IsType(TYPE_XYZ) and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0 end
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
end
function s.zone(e,tp)
	local zone=LOCATION_DECK
	if Duel.IsExistingMatchingCard(T.card,tp,LOCATION_GRAVE,0,5,nil) then zone=zone+LOCATION_EXTRA end
	return zone
end
function s.ready(e,tp) return Duel.IsExistingMatchingCard(s.filter,tp,s.zone(e,tp),0,1,nil,e,tp) end
function s.alarm(e,tp)
	local tc=T.select(tp,HINTMSG_SPSUMMON,s.filter,s.zone(e,tp),0,1,1,nil,e,tp):GetFirst()
	if not tc then return end
	local ex=tc:IsLocation(LOCATION_EXTRA)
	local a=Duel.GetAttacker()
	if Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 and ex and a and a:IsLocation(LOCATION_MZONE) then
		Duel.Remove(a,POS_FACEUP,REASON_EFFECT)
	end
end
