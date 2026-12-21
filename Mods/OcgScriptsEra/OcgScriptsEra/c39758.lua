local s,id,S=c39758,39758,Era.Slime
function s.initial_effect(c)
	S.icejade(c,28762303)
	local loc=LOCATION_GRAVE+LOCATION_REMOVED
	local e=S.effect(c,0,EFFECT_TYPE_IGNITION,LOCATION_MZONE,nil,CATEGORY_SPECIAL_SUMMON,function(e,tp)
		if not S.icePlace(e,tp) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		local tc=S.choose(tp,aux.NecroValleyFilter(s.other),loc,0,HINTMSG_SPSUMMON,e,tp)
		if tc then Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP) end
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetMZoneCount(tp,c)>0 and Duel.IsExistingMatchingCard(s.other,tp,loc,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,loc)
	end)
end
function s.other(c,e,tp)
	return (not c:IsLocation(LOCATION_REMOVED) or c:IsFaceup()) and S.other(c,e,tp)
end
