--淫画のすり替え / 淫画的偷换 / Painting Switcheroo
local s,id=GetID()
local FORGED_ID=199711
function s.initial_effect(c)
	--① When opponent activates a card/effect on the field while you control a face-up "Painting" card:
	--Shuffle this card and the activated card face-down; opponent picks 1 (fair 50/50 under Master Rule).
	--If they pick this card, negate activation, add the activated card to your hand, and generate "Forged Painting" in opponent's hand.
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_NEGATE+CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_CHAINING)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.pfilter(tc)
	return tc:IsFaceup() and tc:IsSetCard(SET_ERA_PAINTING)
end
function s.condition(e,tp,eg,ep,ev,re,r,rp)
	if ep==tp then return false end
	local loc=Duel.GetChainInfo(ev,CHAININFO_TRIGGERING_LOCATION)
	if (loc&(LOCATION_ONFIELD+LOCATION_FZONE))==0 then return false end
	return Duel.IsChainNegatable(ev)
		and Duel.IsExistingMatchingCard(s.pfilter,tp,LOCATION_ONFIELD,0,1,e:GetHandler())
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	--Master Rule adaptation: symmetric 50/50 selection instead of eraOCG2's RAND:1 player-always-wins cheat.
	local pick=Duel.SelectOption(1-tp,aux.Stringid(id,1),aux.Stringid(id,2))
	local secret=math.random(0,1)
	if pick==secret then
		--Opponent picked the activated card: its effect resolves normally.
		return
	end
	--Opponent picked Painting Switcheroo: negate activation, steal activated card to hand, give Forged Painting.
	if Duel.NegateActivation(ev) then
		local rc=re:GetHandler()
		if rc and rc:IsRelateToEffect(re) then
			rc:CancelToGrave()
			Duel.SendtoHand(rc,tp,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,rc)
		end
		local fake=Duel.CreateToken(1-tp,FORGED_ID)
		if fake then
			Duel.SendtoHand(fake,1-tp,REASON_EFFECT)
		end
	end
end
