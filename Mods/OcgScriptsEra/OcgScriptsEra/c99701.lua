local s,id,T=c99701,99701,Era.Tentacle
function s.initial_effect(c)
	T.trap(c)
	T.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_ATTACK_ANNOUNCE,nil,s.gas,nil,T.deployed)
end
function s.gas(e,tp)
	local c=e:GetHandler()
	for tc in aux.Next(Duel.GetMatchingGroup(Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,nil)) do
		if not tc:IsImmuneToEffect(e) then
			Era.GrantTouch(tc,true)
			Era.SetAroused(tc,c)
			T.apply(c,tc,EFFECT_DISABLE)
			T.apply(c,tc,EFFECT_DISABLE_EFFECT)
		end
	end
end
