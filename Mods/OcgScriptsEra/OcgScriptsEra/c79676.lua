--Live☆Win Triple Seven (eraOCG2 79676)
local s,id=c79676,79676
function s.initial_effect(c)
	--① OPT Quick-Play: Roll 3 dice
	-- All 7: destroy all opp cards & draw 2
	-- All same (not 7): destroy all opp cards
	-- 2 same: destroy 1 opp card
	-- All different: destroy all your cards
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DICE+CATEGORY_DESTROY+CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(s.tg)
	e1:SetOperation(s.op)
	c:RegisterEffect(e1)
end
function s.tg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_DICE,nil,0,tp,3)
end
function s.op(e,tp,eg,ep,ev,re,r,rp)
	local d=Era.LiveWinDice(tp,3,e:GetHandler())
	local a,b,c=d[1],d[2],d[3]
	if a==7 and b==7 and c==7 then
		local g=Duel.GetFieldGroup(tp,0,LOCATION_ONFIELD)
		if #g>0 then Duel.Destroy(g,REASON_EFFECT) end
		Duel.Draw(tp,2,REASON_EFFECT)
	elseif a==b and b==c then
		local g=Duel.GetFieldGroup(tp,0,LOCATION_ONFIELD)
		if #g>0 then Duel.Destroy(g,REASON_EFFECT) end
	elseif a==b or b==c or a==c then
		local g=Duel.GetFieldGroup(tp,0,LOCATION_ONFIELD)
		if #g>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
			local dg=g:Select(tp,1,1,nil)
			Duel.Destroy(dg,REASON_EFFECT)
		end
	else
		local g=Duel.GetFieldGroup(tp,LOCATION_ONFIELD,0)
		g:RemoveCard(e:GetHandler())
		if #g>0 then Duel.Destroy(g,REASON_EFFECT) end
	end
end
