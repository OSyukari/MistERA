-- Succubus Magic Paizuri (79902)
local s,id=GetID()
local SET_SUCCUBUS_GIRL=SET_SUCCUBUS_GIRL or 0xe77
local SET_MAGICIAN_GIRL=SET_MAGICIAN_GIRL or 0x20a2
local NECTAR_ID=159850

function s.initial_effect(c)
	-- ① Target 1-3 Succubus Girl monsters; lose 300 LP & generate Sage's Nectar per target, then optionally banish GY Succubus Girl Spells to destroy opp S/T
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DESTROY+CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② GY ignition: banish self; add 1 Magician Girl monster or 79900 from Deck or GY
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
end

function s.sgmon(c)
	return c:IsFaceup() and c:IsSetCard(SET_SUCCUBUS_GIRL)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(tp) and s.sgmon(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.sgmon,tp,LOCATION_MZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	Duel.SelectTarget(tp,s.sgmon,tp,LOCATION_MZONE,0,1,3,nil)
end
function s.rmfilter(c)
	return c:IsSetCard(SET_SUCCUBUS_GIRL) and c:IsType(TYPE_SPELL) and c:IsAbleToRemove()
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tg=Duel.GetTargetsRelateToChain()
	if #tg==0 then return end
	local ct=#tg
	Era.Trigger(c,"paizuri",tg,ct,tg:GetFirst(),tp)
	if Duel.GetFlagEffect(tp,79905)==0 then
		Duel.SetLP(tp,math.max(0,Duel.GetLP(tp)-300*ct))
	end
	for i=1,ct do
		local tok=Duel.CreateToken(tp,NECTAR_ID)
		Duel.SendtoGrave(tok,REASON_EFFECT)
	end
	local maxCount=Duel.GetMatchingGroupCount(s.sgmon,tp,LOCATION_MZONE,0,nil)
	for i=1,maxCount do
		if not Duel.IsExistingMatchingCard(s.rmfilter,tp,LOCATION_GRAVE,0,1,nil)
			or not Duel.IsExistingMatchingCard(Card.IsType,tp,0,LOCATION_ONFIELD,1,nil,TYPE_SPELL+TYPE_TRAP) then
			break
		end
		if not Duel.SelectYesNo(tp,aux.Stringid(id,0)) then break end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local rg=Duel.SelectMatchingCard(tp,s.rmfilter,tp,LOCATION_GRAVE,0,1,1,nil)
		if #rg>0 and Duel.Remove(rg,POS_FACEUP,REASON_EFFECT)>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
			local dg=Duel.SelectMatchingCard(tp,Card.IsType,tp,0,LOCATION_ONFIELD,1,1,nil,TYPE_SPELL+TYPE_TRAP)
			if #dg>0 then
				Duel.Destroy(dg,REASON_EFFECT)
			end
		else
			break
		end
	end
end

function s.thfilter(c)
	return c:IsAbleToHand() and (c:IsCode(79900) or (c:IsSetCard(SET_MAGICIAN_GIRL) and c:IsType(TYPE_MONSTER)))
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.thfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
