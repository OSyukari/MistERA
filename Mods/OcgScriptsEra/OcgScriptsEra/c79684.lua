-- Trip Treat Truck
function c79684.initial_effect(c)
	local activate=Effect.CreateEffect(c)
	activate:SetType(EFFECT_TYPE_ACTIVATE)
	activate:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(activate)
	for _,code in ipairs({EFFECT_TRAP_ACT_IN_HAND,EFFECT_QP_ACT_IN_NTPHAND}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD)
		e:SetCode(code)
		e:SetRange(LOCATION_FZONE)
		e:SetTargetRange(LOCATION_HAND,0)
		e:SetTarget(function(_,tc) return Era.Sugar.treat(tc) end)
		c:RegisterEffect(e)
	end
	-- eraOCG2 79684: 效果后诱发 ("「シュガァラッシュ」速攻魔法・罠カードが発動した場合").
	-- Must be TRIGGER_O + EVENT_CHAIN_SOLVED + EFFECT_FLAG_DELAY so it enters SEGOC (自排连锁) alongside
	-- 59680/59681/59682 in the new chain after the Sugar Rush Spell/Trap resolves.
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e:SetProperty(EFFECT_FLAG_DELAY)
	e:SetCode(EVENT_CHAIN_SOLVED)
	e:SetRange(LOCATION_FZONE)
	e:SetCategory(CATEGORY_TODECK+CATEGORY_DRAW)
	e:SetCondition(function(e,tp,eg,ep,ev,re)
		return re:IsHasType(EFFECT_TYPE_ACTIVATE) and Era.Sugar.treat(re:GetHandler())
	end)
	e:SetCost(c79684.cost)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsPlayerCanDraw(tp,1) end
		Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
	end)
	e:SetOperation(function(e,tp) Duel.Draw(tp,1,REASON_EFFECT) end)
	c:RegisterEffect(e)
end
function c79684.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local function filter(c) return Era.Sugar.treat(c) and c:IsAbleToDeckAsCost() end
	if chk==0 then return Duel.IsExistingMatchingCard(filter,tp,LOCATION_GRAVE,0,2,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,filter,tp,LOCATION_GRAVE,0,2,2,nil)
	Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
