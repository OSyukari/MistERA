local s,id,T=c39930,39930,Era.Tentacle
function s.initial_effect(c)
	T.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_HAND+LOCATION_GRAVE,T.self,nil,s.ready,s.cost)
	T.summon(c,2,function(e,tp)
		if T.place(tp,T.pool)>0 then Era.Trigger(e:GetHandler(),"breed",nil,500) end
	end,function(e,tp) return T.canPlace(tp,T.pool) end)
end
function s.filter(c,tp) return T.monster(c) and c:IsAbleToGraveAsCost()
	and (c:IsControler(tp) or Duel.GetLocationCount(tp,LOCATION_MZONE)>0) end
function s.ready(e,tp) return e:GetHandler():IsCanBeSpecialSummoned(e,0,tp,false,false) end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,tp) end
	Duel.SendtoGrave(T.select(tp,HINTMSG_TOGRAVE,s.filter,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,tp),REASON_COST)
end
