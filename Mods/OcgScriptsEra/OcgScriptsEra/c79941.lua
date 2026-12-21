local s,id,T=c79941,79941,Era.Tentacle
function s.initial_effect(c)
	T.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,function(e,tp)
		Era.Trigger(e:GetHandler(),"incubate",nil,500)
	end,nil,nil,nil,nil,false)
	T.effect(c,2,T.trigger,EVENT_DESTROYED,nil,s.deploy,s.ready,nil,nil,EFFECT_FLAG_DELAY+EFFECT_FLAG_DAMAGE_STEP,false)
end
function s.filter(c,e,tp) return T.monster(c) and c:IsLevelBelow(4) and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
function s.ready(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil,e,tp)
end
function s.deploy(e,tp)
	if not s.ready(e,tp) then return end
	local tc=T.select(tp,HINTMSG_SPSUMMON,s.filter,LOCATION_DECK,0,1,1,nil,e,tp):GetFirst()
	if tc and Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP) then
		T.apply(e:GetHandler(),tc,EFFECT_SET_ATTACK_FINAL,0)
		T.apply(e:GetHandler(),tc,EFFECT_SET_DEFENSE_FINAL,0)
		Duel.SpecialSummonComplete()
		Era.Trigger(e:GetHandler(),"hatch",nil,500)
	end
end
