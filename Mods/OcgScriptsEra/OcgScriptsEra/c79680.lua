-- Chocolate
local S=Era.Sugar
function c79680.initial_effect(c)
	S.init(c,function(e,tp,n)
		S.redraw(tp)
		if n>=7 then Duel.SkipPhase(Duel.GetTurnPlayer(),PHASE_BATTLE,RESET_PHASE+PHASE_END,1) end
	end,function(e,tp)
		if not S.search(tp,LOCATION_DECK,S.trip) then return end
		local g=Duel.GetMatchingGroup(function(tc)
			return tc:IsFaceup() and tc:GetCounter(0x1e08)>=2 and tc:IsControlerCanBeChanged()
		end,tp,0,LOCATION_MZONE,nil)
		local ft=Duel.GetLocationCount(tp,LOCATION_MZONE)
		if ft<=0 then return end
		if g:GetCount()>ft then g=g:Select(tp,ft,ft,nil) end
		if g:GetCount()>0 then Duel.GetControl(g,tp) end
	end)
end
