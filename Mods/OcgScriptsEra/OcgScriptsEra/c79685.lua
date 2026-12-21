-- Trip Treat Paradise
function c79685.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetCategory(CATEGORY_RECOVER)
	e:SetCountLimit(1,79685+EFFECT_COUNT_CODE_OATH)
	e:SetOperation(function(e,tp)
		local amount=Era.Sugar.total(1-tp)*500
		if amount>0 then Duel.Recover(1-tp,amount,REASON_EFFECT) end
		if Duel.GetLP(1-tp)>=30000 then Duel.Win(tp,0x40) end
	end)
	c:RegisterEffect(e)
end
