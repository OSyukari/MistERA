--ルードラゴンメイド『ラティス』 (Lewd Dragonmaid "Lady's")
function c39791.initial_effect(c)
	Era.InitLewdDragonmaid(c,39791,ATTRIBUTE_LIGHT,800,{48658295,2061},48658295)
	--① On Xyz Summon: Banish 1 card opponent controls
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(39791,1))
	e1:SetCategory(CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,39791)
	e1:SetCondition(c39791.rmcon)
	e1:SetTarget(c39791.rmtg)
	e1:SetOperation(c39791.rmop)
	c:RegisterEffect(e1)
	--② Standby Phase: +1 Xyz material, add 1 card from GY to hand; if Awakened, also return 1 of your banished cards to GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(39791,2))
	e2:SetCategory(CATEGORY_TOHAND+CATEGORY_TOGRAVE)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_STANDBY)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,39791+100000)
	e2:SetTarget(c39791.thtg)
	e2:SetOperation(c39791.thop)
	c:RegisterEffect(e2)
end
function c39791.rmcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_XYZ)
end
function c39791.rmtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,1-tp,LOCATION_ONFIELD)
end
function c39791.rmop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,1,nil)
	if #g>0 then
		Duel.Remove(g,POS_FACEUP,REASON_EFFECT)
	end
end
function c39791.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToHand,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_GRAVE)
end
function c39791.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local awakened=c:IsRelateToEffect(e) and Era.IsDragonmaidAwakened(c)
	if c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1)
		Era.Trigger(c,"feed",c,0,c)
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Card.IsAbleToHand),tp,LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
	if awakened then
		local rg=Duel.GetMatchingGroup(Card.IsFaceup,tp,LOCATION_REMOVED,0,nil)
		if #rg>0 and Duel.SelectYesNo(tp,aux.Stringid(39791,3)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
			local sg=rg:Select(tp,1,1,nil)
			Duel.SendtoGrave(sg,REASON_EFFECT+REASON_RETURN)
		end
	end
end
