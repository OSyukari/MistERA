-- Climax Magic Female Slave (159837)
-- JP 59837_絶頂魔導王あなたマン.ERB (@CARD_159837)
local s,id=GetID()

function s.initial_effect(c)
	c:EnableCounterPermit(0x1,LOCATION_SZONE)
	-- ①: Mandatory: when controller activates another card/effect, negate & destroy it and place 5 Spell Counters on this card
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY+CATEGORY_COUNTER)
	e1:SetType(EFFECT_TYPE_QUICK_F)
	e1:SetCode(EVENT_CHAINING)
	e1:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCondition(s.negcon)
	e1:SetTarget(s.negtg)
	e1:SetOperation(s.negop)
	c:RegisterEffect(e1)
end

function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsFaceup() and rp==tp and re and re:GetHandler()~=c
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsDestructable() and re:GetHandler():IsRelateToEffect(re) then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() then return end
	if Era.ClimaxMagic.OwnerHasPenis(1-tp) then
		local trig=Duel.GetLP(1-tp)>=20000 and "slave_negate_mega" or "slave_negate"
		Era.NotifyCards(1-tp,nil,{c})
		Stage.Notify("duel:159837:"..trig,1-tp,id,5,1,Era.OriginOwner(c),Era.OriginCode(c))
	end
	c:AddCounter(0x1,5)
	if Duel.NegateActivation(ev) and re:GetHandler():IsRelateToEffect(re) then
		Duel.Destroy(eg,REASON_EFFECT)
	end
end
