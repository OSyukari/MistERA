local s,id,T=c99831,99831,Era.Tentacle
function s.initial_effect(c)
	T.trap(c)
	T.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_CHAINING,nil,function(e,tp,eg,ep,ev) Duel.NegateEffect(ev) end,nil,T.negatable,s.cost)
end
function s.filter(c) return (T.young(c) or Era.IsSeedbed(c)) and c:IsAbleToGraveAsCost() end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_ONFIELD,0,1,nil) end
	local tc=T.select(tp,HINTMSG_TOGRAVE,s.filter,LOCATION_ONFIELD,0,1,1,nil):GetFirst()
	local child=tc:IsCode(79941)
	if Duel.SendtoGrave(tc,REASON_COST)>0 then
		if child then Era.Trigger(e:GetHandler(),"wall_owner",nil,500)
		else Era.Trigger(e:GetHandler(),"tentacle_wall",tc,500) end
	end
end
