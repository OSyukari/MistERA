local s,id,T=c39931,39931,Era.Tentacle
function s.initial_effect(c)
	T.effect(c,1,T.watch,EVENT_TO_GRAVE,LOCATION_HAND+LOCATION_GRAVE,s.deploy,T.canSelf,T.sent)
end
function s.deploy(e,tp)
	if not T.self(e,tp) then return end
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(T.monster,tp,LOCATION_MZONE,0,nil)
	for tc in aux.Next(g) do
		T.apply(c,tc,EFFECT_UPDATE_ATTACK,500,T.turn)
		T.apply(c,tc,EFFECT_UPDATE_DEFENSE,500,T.turn)
		local shield=Effect.CreateEffect(c)
		shield:SetType(EFFECT_TYPE_SINGLE)
		shield:SetCode(EFFECT_INDESTRUCTABLE_COUNT)
		shield:SetCountLimit(1)
		shield:SetValue(function(e,re,r,rp) return r&REASON_EFFECT~=0 end)
		shield:SetReset(T.turn)
		tc:RegisterEffect(shield)
	end
	Era.Trigger(c,"squeeze",nil,500)
end
