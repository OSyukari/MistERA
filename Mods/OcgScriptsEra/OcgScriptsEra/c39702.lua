local s,id,T=c39702,39702,Era.Tentacle
function s.initial_effect(c)
	T.deploy(c,T.either)
	T.effect(c,2,T.forced,EVENT_PHASE+PHASE_END,LOCATION_MZONE,s.mark,nil,
		function(e,tp) return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end)
end
function s.mark(e,tp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(Era.FemaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	for tc in aux.Next(g) do
		if not tc:IsImmuneToEffect(e) then
			Era.MarkSeedbed(tc)
			Era.Trigger(c,"seedbed_fog",tc,100)
		end
	end
end
