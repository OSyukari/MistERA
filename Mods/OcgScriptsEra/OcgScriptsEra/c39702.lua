local s,id,T=c39702,39702,Era.Tentacle
function s.initial_effect(c)
	T.deploy(c,T.either)
	T.effect(c,2,T.forced,EVENT_PHASE+PHASE_END,LOCATION_MZONE,s.mark,nil,
		function(e,tp) return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end)
end
function s.mark(e,tp)
	local c=e:GetHandler()
	-- JP 39702 L117-148: print 【空気妊娠】 once, then loop opponent field (no body text) and own field (L140-141 text).
	local first=true
	for _,side in ipairs({{0,LOCATION_MZONE,0},{LOCATION_MZONE,0,2}}) do
		local g=Duel.GetMatchingGroup(Era.FemaleFilter,tp,side[1],side[2],nil)
		for tc in aux.Next(g) do
			if not tc:IsImmuneToEffect(e) then
				Era.MarkSeedbed(tc)
				Era.Trigger(c,"seedbed_fog",tc,side[3]+(first and 0 or 1))
				first=false
			end
		end
	end
end
