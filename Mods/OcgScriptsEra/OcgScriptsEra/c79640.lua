-- Sealed Toy - Ball Gag
function c79640.initial_effect(c)
	Era.Toys.init(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_QUICK_O)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetCountLimit(1,EFFECT_COUNT_CODE_CHAIN)
	e:SetRange(LOCATION_ONFIELD)
	e:SetCondition(function(_,tp) return not Duel.EraVictoryRecorded and Era.Toys.count(tp,true)>=5 end)
	e:SetOperation(function(e,tp)
		-- Another copy can already be on the chain when the first win resolves.
		if Duel.EraVictoryRecorded then return end
		Duel.EraVictoryRecorded=true
		Era.Trigger(c,"break_duelist",nil,5)
		Duel.Win(tp,0x41)
	end)
	c:RegisterEffect(e)
end
