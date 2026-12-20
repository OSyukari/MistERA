--199602 解除ボタン（TSP） (Release Button (TSP))
local s,id=GetID()
function s.initial_effect(c)
	--Can be activated from hand during opponent's turn
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetCode(EFFECT_QP_ACT_IN_NTURN)
	c:RegisterEffect(e0)
	--① Choose 1 monster frozen by 99602 (Time Stop Switch) -> release it from all 99602 effects; remove this card from duel after activation
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.tspfilter(c)
	return c:IsFaceup() and c:GetFlagEffect(99602)>0
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.tspfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
	local tc=Duel.SelectMatchingCard(tp,s.tspfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil):GetFirst()
	if tc then
		tc:ResetFlagEffect(99602)
		Era.Trigger(c,"release",tc,0,c)
	end
	if c:IsRelateToEffect(e) then
		c:CancelToGrave()
		Duel.SendtoDeck(c,nil,-2,REASON_EFFECT)
	end
end
